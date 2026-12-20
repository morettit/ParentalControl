using System.Buffers.Binary;
using System.Collections.Frozen;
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
    IOptionsMonitor<ProtectionOptions> settings) : BackgroundService
{
    public const string BlockedSource = "hosts-blocklist";

    // The "canary" name Firefox looks up before turning on DNS over HTTPS by itself.
    public const string FirefoxCanaryDomain = "use-application-dns.net";

    // Names answered NXDOMAIN for every account and never recorded: Firefox then does not turn on
    // DNS over HTTPS by itself, and Apple devices turn iCloud Private Relay off on this network.
    public static FrozenSet<string> CanaryDomains { get; } =
        new[] { FirefoxCanaryDomain, "mask.icloud.com", "mask-h2.icloud.com" }
            .ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    private const int MaxBatchSize = 1_000;
    private const int MaxDnsMessageSize = 4_096;
    private const int MaxConcurrentQueries = 256;
    private const int EphemeralPortAttempts = 20;
    private static readonly TimeSpan StoreRetryDelay = TimeSpan.FromMinutes(15);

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
    private readonly SemaphoreSlim _settingsChanged = new(0, 1);
    private readonly Lock _upstreamGate = new();
    private readonly Lock _blocksGate = new();
    private readonly TaskCompletionSource<bool> _dnsProxyReady =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ActiveBlocks _blocks = new(BlockedDomainMap.Empty, FilterScope.Complete);
    private IPEndPoint? _upstream;
    private Socket? _udpSocket;
    private Socket? _tcpSocket;
    private Socket? _udpSocketV6;
    private Socket? _tcpSocketV6;
    private SQLiteTrackingStore? _store;
    private TrackingOptions? _storeOptions;
    private TrackingOptions? _failedStoreOptions;
    private DateTimeOffset _retryStoreAt;
    private volatile bool _storeUnavailable;

    public TimeSpan UpstreamTimeout { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan TcpClientTimeout { get; init; } = TimeSpan.FromSeconds(10);

    // Completes with true once the local DNS proxy listens, false if the port is unavailable.
    public Task<bool> DnsProxyReady => _dnsProxyReady.Task;
    public IPEndPoint? DnsEndpoint { get; private set; }

    // nftables sends the IPv6 queries of Linux to ::1, on the port of the IPv4 proxy. Windows
    // points its network adapters at 127.0.0.1 only.
    public bool ListenOnIPv6Loopback { get; init; } = !OperatingSystem.IsWindows();

    // Null when IPv6 is off, unavailable or its port is taken: the IPv4 proxy keeps answering.
    public IPEndPoint? DnsEndpointV6 { get; private set; }

    // Which categories apply to the people at the computer, and who is recorded with a block.
    public FilterScope Scope => Volatile.Read(ref _blocks).Scope;

    // The blocked domains in force, with all their categories.
    public BlockedDomainMap BlockedDomains => Volatile.Read(ref _blocks).Map;

    public void UpdateBlockedDomains(BlockedDomainMap blockedDomains)
    {
        UpdateBlocks(blockedDomains, null);
    }

    public void SetScope(FilterScope scope)
    {
        UpdateBlocks(null, scope);
    }

    public bool TryEnqueue(TrackingRecord record)
    {
        return _channel.Writer.TryWrite(record);
    }

    public string? FindCategory(string domain)
    {
        return Volatile.Read(ref _blocks).View.FindCategory(domain);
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
        using var subscription = settings.OnChange((options, _) => OnSettingsChanged(options));

        // The proxy always runs: once installed, Windows resolves every name through it,
        // so Tracking.Enabled only controls whether blocked queries are recorded.
        var dnsProxy = RunDnsProxyAsync(stoppingToken);
        try
        {
            await RunRecorderAsync(stoppingToken);
            await dnsProxy;
        }
        finally
        {
            await CloseStoreAsync();
        }
    }

    // Each cycle re-reads the settings, so enabling or disabling tracking and moving the
    // database take effect without restarting; a settings change wakes the cycle at once.
    private async Task RunRecorderAsync(CancellationToken stoppingToken)
    {
        var nextRetention = DateTimeOffset.UtcNow;
        do
        {
            var tracking = settings.CurrentValue.Tracking;
            try
            {
                if (!tracking.Enabled)
                {
                    await CloseStoreAsync();
                    // Enabling tracking again retries a previously failing database at once.
                    _failedStoreOptions = null;
                }
                else
                {
                    if (RequiresNewStore(tracking))
                    {
                        await CloseStoreAsync();
                        if (await TryOpenStoreAsync(tracking))
                        {
                            nextRetention = DateTimeOffset.UtcNow;
                        }
                    }

                    if (_store is not null)
                    {
                        await FlushPendingAsync(stoppingToken);
                        if (DateTimeOffset.UtcNow >= nextRetention)
                        {
                            await _store.ApplyRetentionAsync(
                                DateTimeOffset.UtcNow,
                                stoppingToken);
                            nextRetention = DateTimeOffset.UtcNow.AddHours(
                                Math.Max(1, tracking.RetentionMaintenanceIntervalHours));
                            logger.LogInformation("Tracking retention maintenance completed.");
                        }
                    }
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

            try
            {
                await _settingsChanged.WaitAsync(
                    TimeSpan.FromSeconds(Math.Clamp(tracking.FlushIntervalSeconds, 5, 3600)),
                    stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
        while (!stoppingToken.IsCancellationRequested);
    }

    private bool RequiresNewStore(TrackingOptions tracking)
    {
        if (_storeOptions is not null)
        {
            return !HasSameStoreLocation(_storeOptions, tracking);
        }

        // After a failure the same location is retried later, a different one at once.
        return _failedStoreOptions is null ||
               !HasSameStoreLocation(_failedStoreOptions, tracking) ||
               DateTimeOffset.UtcNow >= _retryStoreAt;
    }

    private static bool HasSameStoreLocation(TrackingOptions current, TrackingOptions next)
    {
        return string.Equals(
                   Path.GetFullPath(current.DatabasePath),
                   Path.GetFullPath(next.DatabasePath),
                   StringComparison.OrdinalIgnoreCase) &&
               string.Equals(
                   Path.GetFullPath(current.BackupDirectory),
                   Path.GetFullPath(next.BackupDirectory),
                   StringComparison.OrdinalIgnoreCase) &&
               current.BackupCount == next.BackupCount;
    }

    private async Task<bool> TryOpenStoreAsync(TrackingOptions tracking)
    {
        SQLiteTrackingStore? store = null;
        try
        {
            store = new SQLiteTrackingStore(tracking);
            await store.InitializeAsync(CancellationToken.None);
            _store = store;
            _storeOptions = tracking;
            _failedStoreOptions = null;
            _storeUnavailable = false;
            return true;
        }
        catch (Exception ex) when (
            ex is SqliteException
                or IOException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException)
        {
            if (store is not null)
            {
                await store.DisposeAsync();
            }
            _failedStoreOptions = tracking;
            _retryStoreAt = DateTimeOffset.UtcNow.Add(StoreRetryDelay);
            _storeUnavailable = true;
            logger.LogError(ex,
                "The tracking database is unavailable; blocked queries will not be recorded.");
            return false;
        }
    }

    private async Task CloseStoreAsync()
    {
        if (_store is null)
        {
            return;
        }

        try
        {
            await FlushPendingAsync(_store, CancellationToken.None);
        }
        catch (Exception ex) when (ex is SqliteException or IOException)
        {
            logger.LogError(ex, "Could not persist pending tracking records.");
        }
        await _store.DisposeAsync();
        _store = null;
        _storeOptions = null;
    }

    private Task FlushPendingAsync(CancellationToken cancellationToken)
    {
        return _store is null
            ? Task.CompletedTask
            : FlushPendingAsync(_store, cancellationToken);
    }

    private async Task FlushPendingAsync(
        SQLiteTrackingStore store,
        CancellationToken cancellationToken)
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

            await store.WriteAsync(_pending, cancellationToken);
            _pending.Clear();
        }
    }

    private void RecordBlocked(string domain, string category, FilterScope scope)
    {
        if (settings.CurrentValue.Tracking.Enabled && !_storeUnavailable)
        {
            TryEnqueue(new TrackingRecord(
                DateTimeOffset.UtcNow,
                domain,
                category,
                BlockedSource,
                true,
                scope.UserSid,
                scope.UserName));
        }
    }

    // The lists and the scope change from different workers: each update keeps the other part.
    private void UpdateBlocks(BlockedDomainMap? blockedDomains, FilterScope? scope)
    {
        lock (_blocksGate)
        {
            var current = _blocks;
            Volatile.Write(
                ref _blocks,
                new ActiveBlocks(blockedDomains ?? current.Map, scope ?? current.Scope));
        }
    }

    private void OnSettingsChanged(ProtectionOptions options)
    {
        ConfigureUpstream();
        if (DnsEndpoint is { } endpoint &&
            options.Tracking.DnsPort != 0 &&
            options.Tracking.DnsPort != endpoint.Port)
        {
            logger.LogWarning(
                "Tracking.DnsPort changes take effect after the service restarts.");
        }

        if (_settingsChanged.CurrentCount > 0)
        {
            return;
        }
        try
        {
            _settingsChanged.Release();
        }
        catch (SemaphoreFullException)
        {
            // A wake-up is already pending.
        }
    }

    private async Task RunDnsProxyAsync(CancellationToken stoppingToken)
    {
        try
        {
            if (!TryBindSockets(settings.CurrentValue.Tracking.DnsPort))
            {
                return;
            }

            if (ListenOnIPv6Loopback)
            {
                TryBindIPv6(DnsEndpoint!.Port);
            }

            ConfigureUpstream();
            _dnsProxyReady.TrySetResult(true);
            await Task.WhenAll(
                ListenUdpAsync(_udpSocket!, stoppingToken),
                ListenTcpAsync(_tcpSocket, stoppingToken),
                ListenUdpAsync(_udpSocketV6, stoppingToken),
                ListenTcpAsync(_tcpSocketV6, stoppingToken));
        }
        finally
        {
            // No effect once the proxy reported it is listening.
            _dnsProxyReady.TrySetResult(false);
            _udpSocket?.Dispose();
            _tcpSocket?.Dispose();
            _udpSocketV6?.Dispose();
            _tcpSocketV6?.Dispose();
        }
    }

    // Both protocols on the same port as IPv4, or neither of them.
    private void TryBindIPv6(int port)
    {
        try
        {
            _udpSocketV6 = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp);
            _udpSocketV6.Bind(new IPEndPoint(IPAddress.IPv6Loopback, port));
            _tcpSocketV6 = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp);
            _tcpSocketV6.Bind(new IPEndPoint(IPAddress.IPv6Loopback, port));
            _tcpSocketV6.Listen(64);
            DnsEndpointV6 = (IPEndPoint)_udpSocketV6.LocalEndPoint!;
        }
        catch (SocketException ex)
        {
            logger.LogInformation(ex, "Not listening on [::1]:{Port}; the IPv4 DNS proxy keeps answering.", port);
            _udpSocketV6?.Dispose();
            _tcpSocketV6?.Dispose();
            _udpSocketV6 = null;
            _tcpSocketV6 = null;
        }
    }

    // Port 0 lets the system choose the number, as the tests do. TCP takes the number given to UDP,
    // which another program may already hold for TCP, so a few numbers are tried. A fixed port,
    // such as 53, keeps answering over UDP when its TCP side is taken.
    private bool TryBindSockets(int port)
    {
        var attempts = port == 0 ? EphemeralPortAttempts : 1;
        SocketException? tcpError = null;
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            if (attempt > 1)
            {
                _udpSocket!.Dispose();
                _udpSocket = null;
            }
            if (!TryBindUdp(port))
            {
                return false;
            }

            tcpError = TryBindTcp(DnsEndpoint!.Port);
            if (tcpError is null)
            {
                return true;
            }
        }

        logger.LogWarning(tcpError,
            "Could not listen on TCP DNS port {Port}.",
            DnsEndpoint!.Port);
        return true;
    }

    private bool TryBindUdp(int port)
    {
        try
        {
            _udpSocket = new Socket(
                AddressFamily.InterNetwork,
                SocketType.Dgram,
                ProtocolType.Udp);
            _udpSocket.Bind(new IPEndPoint(IPAddress.Loopback, port));
            DnsEndpoint = (IPEndPoint)_udpSocket.LocalEndPoint!;
            return true;
        }
        catch (SocketException ex)
        {
            logger.LogWarning(ex,
                "Could not listen on DNS port {Port}; the local DNS proxy is disabled.",
                port);
            _udpSocket?.Dispose();
            _udpSocket = null;
            return false;
        }
    }

    private SocketException? TryBindTcp(int port)
    {
        try
        {
            _tcpSocket = new Socket(
                AddressFamily.InterNetwork,
                SocketType.Stream,
                ProtocolType.Tcp);
            _tcpSocket.Bind(new IPEndPoint(IPAddress.Loopback, port));
            _tcpSocket.Listen(64);
            return null;
        }
        catch (SocketException ex)
        {
            _tcpSocket?.Dispose();
            _tcpSocket = null;
            return ex;
        }
    }

    // Serialized and always based on the latest settings, so a reload racing with the proxy
    // start-up can never leave a stale upstream behind.
    private void ConfigureUpstream()
    {
        lock (_upstreamGate)
        {
            var tracking = settings.CurrentValue.Tracking;
            IPEndPoint? upstream = null;
            if (!DnsEndpointParser.TryParse(tracking.UpstreamDns, out var parsed))
            {
                logger.LogError(
                    "Tracking.UpstreamDns '{UpstreamDns}' is not a valid IP address; allowed queries will fail.",
                    tracking.UpstreamDns);
            }
            else if (IPAddress.IsLoopback(parsed.Address) &&
                     parsed.Port == DnsEndpoint?.Port)
            {
                logger.LogError(
                    "Tracking.UpstreamDns points to the local DNS proxy itself; allowed queries will fail.");
            }
            else
            {
                upstream = parsed;
            }
            Volatile.Write(ref _upstream, upstream);
        }
    }

    private async Task ListenUdpAsync(Socket? socket, CancellationToken stoppingToken)
    {
        if (socket is null)
        {
            return;
        }

        var anyEndpoint = new IPEndPoint(
            socket.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any,
            0);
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
                socket,
                buffer.AsMemory(0, received.ReceivedBytes),
                received.RemoteEndPoint,
                stoppingToken);
        }
    }

    // The answer leaves from the socket the query came to, IPv4 or IPv6.
    private async Task HandleUdpQueryAsync(
        Socket socket,
        ReadOnlyMemory<byte> query,
        EndPoint client,
        CancellationToken stoppingToken)
    {
        try
        {
            var response = await ResolveAsync(query, ForwardUdpAsync, stoppingToken);
            if (response.Length > 0)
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

        // Firefox and iCloud Private Relay give up their encrypted DNS on networks where these
        // names do not exist: the filter says so for every account, without recording a block.
        if (CanaryDomains.Contains(question.Name.TrimEnd('.')))
        {
            return DnsMessage.BuildNameErrorDnsResponse(query.Span);
        }

        var blocks = Volatile.Read(ref _blocks);
        var category = blocks.View.FindCategory(question.Name);
        if (category is null)
        {
            return await forward(query, cancellationToken);
        }

        RecordBlocked(question.Name, category, blocks.Scope);
        return DnsMessage.BuildBlockedDnsResponse(query.Span);
    }

    private async Task<byte[]> ForwardUdpAsync(
        ReadOnlyMemory<byte> query,
        CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _upstream) is not { } upstreamEndpoint)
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

    private async Task ListenTcpAsync(Socket? listener, CancellationToken stoppingToken)
    {
        if (listener is null)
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
        if (Volatile.Read(ref _upstream) is not { } upstreamEndpoint)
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

    // The lists together with the scope they are seen through, replaced as a whole.
    private sealed class ActiveBlocks(BlockedDomainMap map, FilterScope scope)
    {
        public BlockedDomainMap Map { get; } = map;

        public FilterScope Scope { get; } = scope;

        public BlockedDomainView View { get; } = map.CreateView(scope.Includes);
    }
}
