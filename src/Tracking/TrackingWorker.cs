using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ParentalControl.Configuration;

namespace ParentalControl.Tracking;

public sealed class TrackingWorker(
    ILogger<TrackingWorker> logger,
    IOptions<ProtectionOptions> options) : BackgroundService
{
    public const string BlockedSource = "hosts-blocklist";
    private const int MaxBatchSize = 1_000;
    private const int MaxDnsMessageSize = 4_096;
    private const int MaxConcurrentQueries = 256;

    private readonly TrackingOptions _tracking = options.Value.Tracking;
    private readonly Channel<TrackingRecord> _channel =
        Channel.CreateBounded<TrackingRecord>(new BoundedChannelOptions(100_000)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });
    private readonly List<TrackingRecord> _pending = [];
    private readonly SemaphoreSlim _querySlots =
        new(MaxConcurrentQueries, MaxConcurrentQueries);
    private readonly TaskCompletionSource<bool> _dnsProxyReady =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SQLiteTrackingStore _store = new(options.Value.Tracking);
    private IReadOnlyDictionary<string, string> _blockedCategories =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private IPEndPoint? _upstream;
    private Socket? _udpSocket;
    private Socket? _tcpSocket;
    private volatile bool _storeUnavailable;

    public TimeSpan UpstreamTimeout { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan TcpClientTimeout { get; init; } = TimeSpan.FromSeconds(10);

    // Completes with true once the local DNS proxy listens, false if the port is unavailable.
    public Task<bool> DnsProxyReady => _dnsProxyReady.Task;
    public IPEndPoint? DnsEndpoint { get; private set; }

    public void UpdateBlockedDomains(
        IReadOnlyDictionary<string, string> categoryByDomain)
    {
        Volatile.Write(ref _blockedCategories, categoryByDomain);
    }

    public bool TryEnqueue(TrackingRecord record)
    {
        return _channel.Writer.TryWrite(record);
    }

    public string? FindCategory(string domain)
    {
        return FindCategoryForDomain(
            Volatile.Read(ref _blockedCategories),
            domain);
    }

    public static string? FindCategoryForDomain(
        IReadOnlyDictionary<string, string> blockedCategories,
        string domain)
    {
        var candidate = domain.Trim().TrimStart('.', '*').TrimEnd('.').ToLowerInvariant();
        while (candidate.Length > 0)
        {
            if (blockedCategories.TryGetValue(candidate, out var category))
            {
                return category;
            }

            var separator = candidate.IndexOf('.');
            if (separator < 0)
            {
                break;
            }
            candidate = candidate[(separator + 1)..];
        }
        return null;
    }

    public static async Task<bool> ReceiveExactlyAsync(
        Socket socket,
        Memory<byte> buffer,
        CancellationToken cancellationToken)
    {
        var received = 0;
        while (received < buffer.Length)
        {
            var read = await socket.ReceiveAsync(
                buffer[received..],
                SocketFlags.None,
                cancellationToken);
            if (read == 0)
            {
                return false;
            }
            received += read;
        }
        return true;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The proxy always runs: once installed, Windows resolves every name through it,
        // so Tracking.Enabled only controls whether blocked queries are recorded.
        var dnsProxy = RunDnsProxyAsync(stoppingToken);
        try
        {
            if (_tracking.Enabled && await TryInitializeStoreAsync())
            {
                await RunRecorderAsync(stoppingToken);
            }
            await dnsProxy;
        }
        finally
        {
            await _store.DisposeAsync();
        }
    }

    private async Task<bool> TryInitializeStoreAsync()
    {
        try
        {
            await _store.InitializeAsync(CancellationToken.None);
            return true;
        }
        catch (Exception ex) when (
            ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            _storeUnavailable = true;
            logger.LogError(ex,
                "The tracking database is unavailable; blocked queries will not be recorded.");
            return false;
        }
    }

    private async Task RunRecorderAsync(CancellationToken stoppingToken)
    {
        var flushInterval = TimeSpan.FromSeconds(
            Math.Max(5, _tracking.FlushIntervalSeconds));
        var retentionInterval = TimeSpan.FromHours(
            Math.Max(1, _tracking.RetentionMaintenanceIntervalHours));
        var nextRetention = DateTimeOffset.UtcNow;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(flushInterval, stoppingToken);
                await FlushPendingAsync(stoppingToken);

                if (DateTimeOffset.UtcNow >= nextRetention)
                {
                    await _store.ApplyRetentionAsync(
                        DateTimeOffset.UtcNow,
                        stoppingToken);
                    nextRetention = DateTimeOffset.UtcNow.Add(retentionInterval);
                    logger.LogInformation("Tracking retention maintenance completed.");
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Tracking worker encountered an error.");
            }
        }

        try
        {
            await FlushPendingAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is SqliteException or IOException)
        {
            logger.LogError(ex, "Could not persist pending tracking records at shutdown.");
        }
    }

    private async Task FlushPendingAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            while (_pending.Count < MaxBatchSize &&
                   _channel.Reader.TryRead(out var record))
            {
                _pending.Add(record);
            }

            if (_pending.Count == 0)
            {
                return;
            }

            await _store.WriteAsync(_pending, cancellationToken);
            _pending.Clear();
        }
    }

    private void RecordBlocked(string domain, string category)
    {
        if (_tracking.Enabled && !_storeUnavailable)
        {
            TryEnqueue(new TrackingRecord(
                DateTimeOffset.UtcNow,
                domain,
                category,
                BlockedSource,
                true));
        }
    }

    private async Task RunDnsProxyAsync(CancellationToken stoppingToken)
    {
        if (!TryBindSockets())
        {
            _dnsProxyReady.TrySetResult(false);
            return;
        }

        ConfigureUpstream();
        _dnsProxyReady.TrySetResult(true);
        try
        {
            await Task.WhenAll(
                ListenUdpAsync(_udpSocket!, stoppingToken),
                ListenTcpAsync(stoppingToken));
        }
        finally
        {
            _udpSocket?.Dispose();
            _tcpSocket?.Dispose();
        }
    }

    private bool TryBindSockets()
    {
        try
        {
            _udpSocket = new Socket(
                AddressFamily.InterNetwork,
                SocketType.Dgram,
                ProtocolType.Udp);
            _udpSocket.Bind(new IPEndPoint(IPAddress.Loopback, _tracking.DnsPort));
            DnsEndpoint = (IPEndPoint)_udpSocket.LocalEndPoint!;
        }
        catch (SocketException ex)
        {
            logger.LogWarning(ex,
                "Could not listen on DNS port {Port}; the local DNS proxy is disabled.",
                _tracking.DnsPort);
            _udpSocket?.Dispose();
            _udpSocket = null;
            return false;
        }

        try
        {
            _tcpSocket = new Socket(
                AddressFamily.InterNetwork,
                SocketType.Stream,
                ProtocolType.Tcp);
            _tcpSocket.Bind(new IPEndPoint(IPAddress.Loopback, DnsEndpoint.Port));
            _tcpSocket.Listen(64);
        }
        catch (SocketException ex)
        {
            logger.LogWarning(ex,
                "Could not listen on TCP DNS port {Port}.",
                DnsEndpoint.Port);
            _tcpSocket?.Dispose();
            _tcpSocket = null;
        }
        return true;
    }

    private void ConfigureUpstream()
    {
        if (!DnsEndpointParser.TryParse(_tracking.UpstreamDns, out var upstream))
        {
            logger.LogError(
                "Tracking.UpstreamDns '{UpstreamDns}' is not a valid IP address; allowed queries will fail.",
                _tracking.UpstreamDns);
            return;
        }

        if (IPAddress.IsLoopback(upstream.Address) &&
            upstream.Port == DnsEndpoint?.Port)
        {
            logger.LogError(
                "Tracking.UpstreamDns points to the local DNS proxy itself; allowed queries will fail.");
            return;
        }
        _upstream = upstream;
    }

    private async Task ListenUdpAsync(Socket socket, CancellationToken stoppingToken)
    {
        var anyEndpoint = new IPEndPoint(IPAddress.Any, 0);
        while (!stoppingToken.IsCancellationRequested)
        {
            var buffer = new byte[MaxDnsMessageSize];
            SocketReceiveFromResult received;
            try
            {
                received = await socket.ReceiveFromAsync(
                    buffer,
                    SocketFlags.None,
                    anyEndpoint,
                    stoppingToken);
                await _querySlots.WaitAsync(stoppingToken);
            }
            catch (Exception ex) when (
                ex is OperationCanceledException or ObjectDisposedException)
            {
                break;
            }
            catch (SocketException)
            {
                // On Windows an ICMP "port unreachable" for a previous reply surfaces here.
                continue;
            }

            // Each query is answered independently: a slow upstream must never stall the proxy.
            _ = HandleUdpQueryAsync(
                buffer.AsMemory(0, received.ReceivedBytes),
                received.RemoteEndPoint,
                stoppingToken);
        }
    }

    private async Task HandleUdpQueryAsync(
        ReadOnlyMemory<byte> query,
        EndPoint client,
        CancellationToken stoppingToken)
    {
        try
        {
            var response = await ResolveAsync(query, ForwardUdpAsync, stoppingToken);
            if (response.Length > 0 && _udpSocket is { } socket)
            {
                await socket.SendToAsync(
                    response,
                    SocketFlags.None,
                    client,
                    stoppingToken);
            }
        }
        catch (Exception ex) when (
            ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogDebug(ex, "Could not answer a DNS query over UDP.");
        }
        finally
        {
            _querySlots.Release();
        }
    }

    private async Task<byte[]> ResolveAsync(
        ReadOnlyMemory<byte> query,
        Func<ReadOnlyMemory<byte>, CancellationToken, Task<byte[]>> forward,
        CancellationToken cancellationToken)
    {
        if (!DnsMessage.IsQuery(query.Span))
        {
            return [];
        }

        if (!DnsMessage.TryReadQuestion(query.Span, out var question))
        {
            return DnsMessage.BuildFailureDnsResponse(query.Span);
        }

        var category = FindCategory(question.Name);
        if (category is null)
        {
            return await forward(query, cancellationToken);
        }

        RecordBlocked(question.Name, category);
        return DnsMessage.BuildBlockedDnsResponse(query.Span);
    }

    private async Task<byte[]> ForwardUdpAsync(
        ReadOnlyMemory<byte> query,
        CancellationToken cancellationToken)
    {
        if (_upstream is not { } upstreamEndpoint)
        {
            return DnsMessage.BuildFailureDnsResponse(query.Span);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(UpstreamTimeout);
        try
        {
            using var upstream = new Socket(
                upstreamEndpoint.AddressFamily,
                SocketType.Dgram,
                ProtocolType.Udp);
            await upstream.ConnectAsync(upstreamEndpoint, timeout.Token);
            await upstream.SendAsync(query, SocketFlags.None, timeout.Token);

            var buffer = new byte[MaxDnsMessageSize];
            while (true)
            {
                var received = await upstream.ReceiveAsync(
                    buffer,
                    SocketFlags.None,
                    timeout.Token);
                // Datagrams that do not match the query (ID and question) are ignored.
                if (DnsMessage.IsValidDnsResponse(query.Span, buffer.AsSpan(0, received)))
                {
                    return buffer[..received];
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug("The upstream DNS server did not answer in time.");
        }
        catch (SocketException ex)
        {
            logger.LogDebug(ex, "Could not forward an allowed DNS query over UDP.");
        }
        return DnsMessage.BuildFailureDnsResponse(query.Span);
    }

    private async Task ListenTcpAsync(CancellationToken stoppingToken)
    {
        if (_tcpSocket is not { } listener)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            Socket client;
            try
            {
                client = await listener.AcceptAsync(stoppingToken);
            }
            catch (Exception ex) when (
                ex is OperationCanceledException or ObjectDisposedException)
            {
                break;
            }
            catch (SocketException ex)
            {
                logger.LogDebug(ex, "Could not accept a TCP DNS client.");
                continue;
            }

            _ = HandleTcpClientAsync(client, stoppingToken);
        }
    }

    private async Task HandleTcpClientAsync(
        Socket client,
        CancellationToken stoppingToken)
    {
        using (client)
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken))
        {
            timeout.CancelAfter(TcpClientTimeout);
            try
            {
                var lengthPrefix = new byte[2];
                if (!await ReceiveExactlyAsync(client, lengthPrefix, timeout.Token))
                {
                    return;
                }

                var length = BinaryPrimitives.ReadUInt16BigEndian(lengthPrefix);
                if (length is < DnsMessage.HeaderLength or > MaxDnsMessageSize)
                {
                    return;
                }

                var query = new byte[length];
                if (!await ReceiveExactlyAsync(client, query, timeout.Token))
                {
                    return;
                }

                var response = await ResolveAsync(query, ForwardTcpAsync, timeout.Token);
                if (response.Length is 0 or > ushort.MaxValue)
                {
                    return;
                }

                var framed = new byte[response.Length + 2];
                BinaryPrimitives.WriteUInt16BigEndian(framed, (ushort)response.Length);
                response.CopyTo(framed, 2);
                await client.SendAsync(framed, SocketFlags.None, timeout.Token);
            }
            catch (Exception ex) when (
                ex is OperationCanceledException or SocketException or IOException or ObjectDisposedException)
            {
                logger.LogDebug(ex, "Could not answer a DNS query over TCP.");
            }
        }
    }

    private async Task<byte[]> ForwardTcpAsync(
        ReadOnlyMemory<byte> query,
        CancellationToken cancellationToken)
    {
        if (_upstream is not { } upstreamEndpoint)
        {
            return DnsMessage.BuildFailureDnsResponse(query.Span);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(UpstreamTimeout);
        try
        {
            using var upstream = new Socket(
                upstreamEndpoint.AddressFamily,
                SocketType.Stream,
                ProtocolType.Tcp);
            await upstream.ConnectAsync(upstreamEndpoint, timeout.Token);

            var framed = new byte[query.Length + 2];
            BinaryPrimitives.WriteUInt16BigEndian(framed, (ushort)query.Length);
            query.CopyTo(framed.AsMemory(2));
            await upstream.SendAsync(framed, SocketFlags.None, timeout.Token);

            var lengthPrefix = new byte[2];
            if (await ReceiveExactlyAsync(upstream, lengthPrefix, timeout.Token))
            {
                var response = new byte[BinaryPrimitives.ReadUInt16BigEndian(lengthPrefix)];
                if (await ReceiveExactlyAsync(upstream, response, timeout.Token) &&
                    DnsMessage.IsValidDnsResponse(query.Span, response))
                {
                    return response;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug("The upstream DNS server did not answer in time over TCP.");
        }
        catch (SocketException ex)
        {
            logger.LogDebug(ex, "Could not forward an allowed DNS query over TCP.");
        }
        return DnsMessage.BuildFailureDnsResponse(query.Span);
    }
}
