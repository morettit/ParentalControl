using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ParentalControl.Configuration;

namespace ParentalControl.Tracking;

public sealed class TrackingWorker(
    ILogger<TrackingWorker> logger,
    IOptions<ProtectionOptions> options) : BackgroundService
{
    private readonly Channel<TrackingRecord> _channel =
        Channel.CreateBounded<TrackingRecord>(new BoundedChannelOptions(100_000)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });
    private readonly SQLiteTrackingStore _store =
        new(options.Value.Tracking);
    private readonly Lock _mapLock = new();
    private IReadOnlyDictionary<string, string> _blockedCategories =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private Socket? _udpSocket;
    private Socket? _tcpSocket;

    public void UpdateBlockedDomains(
        IReadOnlyDictionary<string, string> categoryByDomain)
    {
        lock (_mapLock)
        {
            _blockedCategories = categoryByDomain;
        }
    }

    public bool TryEnqueue(TrackingRecord record)
    {
        return _channel.Writer.TryWrite(record);
    }

    public static string? FindCategoryForDomain(
        IReadOnlyDictionary<string, string> blockedCategories,
        string domain)
    {
        var normalized = domain.Trim().TrimStart('.', '*').TrimEnd('.').ToLowerInvariant();
        if (blockedCategories.TryGetValue(normalized, out var direct))
        {
            return direct;
        }

        var parent = normalized;
        while (parent.Contains('.', StringComparison.Ordinal))
        {
            var index = parent.IndexOf('.');
            if (index < 0)
            {
                break;
            }
            parent = parent[(index + 1)..];
            if (blockedCategories.TryGetValue(parent, out var parentCategory))
            {
                return parentCategory;
            }
        }
        return null;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _store.InitializeAsync(stoppingToken);
        if (!options.Value.Tracking.Enabled)
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                await _store.DisposeAsync();
            }
            return;
        }

        _ = StartDnsListenerAsync(stoppingToken);
        var buffer = new List<TrackingRecord>();
        var nextRetention = DateTimeOffset.UtcNow
            .AddHours(options.Value.Tracking.RetentionMaintenanceIntervalHours);
        var flushInterval = TimeSpan.FromSeconds(
            Math.Max(5, options.Value.Tracking.FlushIntervalSeconds));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(flushInterval, stoppingToken);
                while (buffer.Count < 1_000 &&
                       _channel.Reader.TryRead(out var record))
                {
                    buffer.Add(record);
                }

                if (buffer.Count > 0)
                {
                    await _store.WriteAsync(buffer, stoppingToken);
                    buffer.Clear();
                }

                if (DateTimeOffset.UtcNow >= nextRetention)
                {
                    await _store.ApplyRetentionAsync(
                        DateTimeOffset.UtcNow,
                        stoppingToken);
                    nextRetention = DateTimeOffset.UtcNow.AddHours(
                        options.Value.Tracking.RetentionMaintenanceIntervalHours);
                    logger.LogInformation("Tracking retention maintenance completed.");
                }

            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Tracking worker encountered an error.");
            }
        }

        await _store.DisposeAsync();
    }

    private async Task StartDnsListenerAsync(CancellationToken stoppingToken)
    {
        _udpSocket = new Socket(
            AddressFamily.InterNetwork,
            SocketType.Dgram,
            ProtocolType.Udp);
        var listenPort = options.Value.Tracking.DnsPort;

        try
        {
            _udpSocket.Bind(new IPEndPoint(IPAddress.Loopback, listenPort));
        }
        catch (SocketException ex)
        {
            logger.LogWarning(ex,
                "Could not listen on DNS port 53; tracking DNS events are disabled.");
            _udpSocket.Dispose();
            _udpSocket = null;
            return;
        }

        _udpSocket.ReceiveTimeout = 1000;
        var udpTask = ListenDnsAsync(stoppingToken);
        var tcpTask = ListenTcpDnsAsync(stoppingToken);
        await Task.WhenAll(udpTask, tcpTask);
    }

    private async Task ListenDnsAsync(CancellationToken stoppingToken)
    {
        if (_udpSocket is null)
        {
            return;
        }

        var buffer = new byte[4096];
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var result = await _udpSocket.ReceiveMessageFromAsync(
                    buffer,
                    SocketFlags.None,
                    new IPEndPoint(IPAddress.Any, 0),
                    stoppingToken);
                var packet = buffer.AsSpan(0, result.ReceivedBytes).ToArray();
                var domain = TryReadDnsName(packet);
                if (domain is null)
                {
                    continue;
                }

                var category = FindCategory(domain);
                if (category is null)
                {
                    await ForwardUdpAsync(packet, result.RemoteEndPoint, stoppingToken);
                    continue;
                }

                TryEnqueue(new TrackingRecord(
                    DateTimeOffset.UtcNow,
                    domain,
                    category,
                    "hosts-blocklist",
                    true));

                var response = BuildBlockedDnsResponse(packet);
                await _udpSocket.SendToAsync(
                    response,
                    SocketFlags.None,
                    result.RemoteEndPoint,
                    stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException)
            {
                // A transient receive timeout or port change should not stop retention.
            }
        }
    }

    private string? FindCategory(string domain)
    {
        lock (_mapLock)
        {
            if (_blockedCategories.TryGetValue(domain, out var direct))
            {
                return direct;
            }

            var parent = domain;
            while (parent.Contains('.', StringComparison.Ordinal))
            {
                if (_blockedCategories.TryGetValue(parent, out var parentCategory))
                {
                    return parentCategory;
                }
                var index = parent.IndexOf('.');
                if (index < 0)
                {
                    break;
                }
                parent = parent[(index + 1)..];
            }
            return null;
        }
    }

    public static bool IsValidDnsResponse(
        ReadOnlySpan<byte> request,
        ReadOnlySpan<byte> response)
    {
        if (request.Length < 12 || response.Length < 12)
        {
            return false;
        }

        if (request[0] != response[0] || request[1] != response[1])
        {
            return false;
        }

        var requestQuestionEnd = GetDnsQuestionEnd(request);
        var responseQuestionEnd = GetDnsQuestionEnd(response);
        if (requestQuestionEnd is null ||
            responseQuestionEnd is null ||
            requestQuestionEnd.Value != responseQuestionEnd.Value)
        {
            return false;
        }

        return request.Slice(12, requestQuestionEnd.Value - 12)
            .SequenceEqual(response.Slice(12, responseQuestionEnd.Value - 12));
    }

    private static int? GetDnsQuestionEnd(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 12)
        {
            return null;
        }

        var offset = 12;
        while (offset < packet.Length)
        {
            var length = packet[offset++];
            if (length == 0)
            {
                if (offset + 4 > packet.Length)
                {
                    return null;
                }
                return offset + 4;
            }
            if ((length & 0xc0) != 0 || offset + length > packet.Length)
            {
                return null;
            }
            offset += length;
        }
        return null;
    }

    public static byte[] BuildFailureDnsResponse(ReadOnlySpan<byte> request)
    {
        if (request.Length < 12)
        {
            return [];
        }

        var response = new byte[request.Length];
        request.CopyTo(response);
        response[2] = (byte)(response[2] | 0x80);
        response[3] = (byte)((response[3] & 0xf0) | 0x02);
        response[4] = 0;
        response[5] = 0;
        response[6] = 0;
        response[7] = 0;
        response[8] = 0;
        response[9] = 0;
        response[10] = 0;
        response[11] = 0;
        return response;
    }

    private async Task ForwardUdpAsync(
        byte[] packet,
        EndPoint clientEndpoint,
        CancellationToken cancellationToken)
    {
        try
        {
            using var upstream = new Socket(
                AddressFamily.InterNetwork,
                SocketType.Dgram,
                ProtocolType.Udp);
            var upstreamEndpoint = new IPEndPoint(
                IPAddress.Parse(options.Value.Tracking.UpstreamDns),
                53);
            await upstream.ConnectAsync(upstreamEndpoint, cancellationToken);
            await upstream.SendAsync(packet, SocketFlags.None, cancellationToken);

            var response = new byte[4096];
            var received = await upstream.ReceiveAsync(
                response,
                SocketFlags.None,
                cancellationToken);
            var responseBytes = response.AsSpan(0, received).ToArray();
            if (!IsValidDnsResponse(packet, responseBytes))
            {
                responseBytes = BuildFailureDnsResponse(packet);
            }

            await _udpSocket!.SendToAsync(
                responseBytes,
                SocketFlags.None,
                clientEndpoint,
                cancellationToken);
        }
        catch (Exception ex) when (ex is SocketException or FormatException)
        {
            logger.LogDebug(ex, "Could not forward an allowed DNS query.");
        }
    }

    private async Task ListenTcpDnsAsync(CancellationToken stoppingToken)
    {
        try
        {
            _tcpSocket = new Socket(
                AddressFamily.InterNetwork,
                SocketType.Stream,
                ProtocolType.Tcp);
            _tcpSocket.Bind(new IPEndPoint(
                IPAddress.Loopback,
                options.Value.Tracking.DnsPort));
            _tcpSocket.Listen(64);

            while (!stoppingToken.IsCancellationRequested)
            {
                var client = await _tcpSocket.AcceptAsync(stoppingToken);
                _ = HandleTcpClientAsync(client, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (SocketException ex)
        {
            logger.LogWarning(ex,
                "Could not listen on TCP DNS port {Port}.",
                options.Value.Tracking.DnsPort);
        }
    }

    private async Task HandleTcpClientAsync(
        Socket client,
        CancellationToken stoppingToken)
    {
        using (client)
        {
            try
            {
                var lengthBytes = new byte[2];
                await client.ReceiveAsync(lengthBytes, stoppingToken);
                var length = (lengthBytes[0] << 8) | lengthBytes[1];
                if (length is < 12 or > 4096)
                {
                    return;
                }

                var request = new byte[length];
                var received = 0;
                while (received < request.Length)
                {
                    received += await client.ReceiveAsync(
                        request.AsMemory(received),
                        stoppingToken);
                }

                var domain = TryReadDnsName(request);
                var category = domain is null ? null : FindCategory(domain);
                byte[] response;

                if (category is not null)
                {
                    TryEnqueue(new TrackingRecord(
                        DateTimeOffset.UtcNow,
                        domain!,
                        category,
                        "hosts-blocklist",
                        true));
                    response = BuildBlockedDnsResponse(request);
                }
                else
                {
                    response = await ForwardTcpAsync(request, stoppingToken);
                }

                var responseLength = new byte[] {
                    (byte)(response.Length >> 8),
                    (byte)(response.Length & 0xff)
                };
                await client.SendAsync(responseLength, stoppingToken);
                await client.SendAsync(response, stoppingToken);
            }
            catch (Exception ex) when (
                ex is SocketException or OperationCanceledException)
            {
            }
        }
    }

    private async Task<byte[]> ForwardTcpAsync(
        byte[] request,
        CancellationToken cancellationToken)
    {
        using var upstream = new TcpClient();
        await upstream.ConnectAsync(
            IPAddress.Parse(options.Value.Tracking.UpstreamDns),
            53,
            cancellationToken);
        await using var stream = upstream.GetStream();
        var length = new byte[] {
            (byte)(request.Length >> 8),
            (byte)(request.Length & 0xff)
        };
        await stream.WriteAsync(length, cancellationToken);
        await stream.WriteAsync(request, cancellationToken);
        await stream.FlushAsync(cancellationToken);

        var responseLength = new byte[2];
        await stream.ReadExactlyAsync(responseLength, cancellationToken);
        var responseSize = (responseLength[0] << 8) | responseLength[1];
        var response = new byte[responseSize];
        await stream.ReadExactlyAsync(response, cancellationToken);
        return IsValidDnsResponse(request, response)
            ? response
            : BuildFailureDnsResponse(request);
    }

    private static string? TryReadDnsName(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 12)
        {
            return null;
        }

        var offset = 12;
        var labels = new List<string>();
        while (offset < packet.Length)
        {
            var length = packet[offset++];
            if (length == 0)
            {
                return labels.Count > 0
                    ? string.Join(".", labels).ToLowerInvariant()
                    : null;
            }
            if ((length & 0xc0) != 0 || offset + length > packet.Length)
            {
                return null;
            }
            labels.Add(
                System.Text.Encoding.ASCII.GetString(packet.Slice(offset, length)));
            offset += length;
        }
        return null;
    }

    private static byte[] BuildBlockedDnsResponse(ReadOnlySpan<byte> request)
    {
        var response = new byte[request.Length + 16];
        request.CopyTo(response);
        response[2] = 0x81;
        response[3] = 0x80;
        response[6] = 0;
        response[7] = 1;
        response[8] = 0;
        response[9] = 0;
        response[10] = 0;
        response[11] = 0;

        var offset = request.Length;
        response[offset++] = 0xc0;
        response[offset++] = 0x0c;
        response[offset++] = 0;
        response[offset++] = 1;
        response[offset++] = 0;
        response[offset++] = 1;
        response[offset++] = 0;
        response[offset++] = 0;
        response[offset++] = 0;
        response[offset++] = 60;
        response[offset++] = 0;
        response[offset++] = 4;
        response[offset++] = 0;
        response[offset++] = 0;
        response[offset++] = 0;
        response[offset++] = 0;
        return response[..offset];
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _udpSocket?.Dispose();
        _tcpSocket?.Dispose();
        await base.StopAsync(cancellationToken);
    }
}
