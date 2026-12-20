using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ParentalControl.Application;
using ParentalControl.Configuration;
using ParentalControl.Tracking;

namespace ParentalControl.Tests;

public sealed class DnsProxyTests
{
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task BlockedQueries_AreAnsweredOverUdpAndTcpAndRecorded()
    {
        using var directory = new TemporaryDirectory();
        var options = CreateOptions(directory, upstream: "127.0.0.1:1");
        var worker = await StartAsync(options);
        try
        {
            var query = TestDns.BuildQuery(0x0101, "www.blocked.example");

            var udpAnswer = await TestDns.QueryUdpAsync(worker.DnsEndpoint!, query, ReplyTimeout);
            var tcpAnswer = await TestDns.QueryTcpAsync(worker.DnsEndpoint!, query, ReplyTimeout);

            foreach (var answer in new[] { udpAnswer, tcpAnswer })
            {
                Assert.True(DnsMessage.IsValidDnsResponse(query, answer));
                Assert.Equal(1, TestDns.ReadUInt16(answer, 6));
                Assert.All(answer[^4..], value => Assert.Equal(0, value));
            }
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        var recorded = await ReadRecordsAsync(options.Value.Tracking);
        Assert.Equal(2, recorded.Count);
        Assert.All(recorded, record =>
        {
            Assert.Equal("www.blocked.example", record.Domain);
            Assert.Equal("adult", record.Category);
        });
    }

    [Fact]
    public async Task AllowedQueries_AreRelayedFromTheUpstreamOverUdpAndTcp()
    {
        using var directory = new TemporaryDirectory();
        using var upstream = new FakeUpstream(respond: true);
        var worker = await StartAsync(CreateOptions(directory, upstream.Address));
        try
        {
            var query = TestDns.BuildQuery(0x0202, "allowed.example");

            var udpAnswer = await TestDns.QueryUdpAsync(worker.DnsEndpoint!, query, ReplyTimeout);
            var tcpAnswer = await TestDns.QueryTcpAsync(worker.DnsEndpoint!, query, ReplyTimeout);

            var expected = TestDns.BuildUpstreamAnswer(query);
            Assert.Equal(expected, udpAnswer);
            Assert.Equal(expected, tcpAnswer);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task UnresponsiveUpstream_ReturnsServFailWithoutStallingOtherQueries()
    {
        using var directory = new TemporaryDirectory();
        using var upstream = new FakeUpstream(respond: false);
        var worker = await StartAsync(
            CreateOptions(directory, upstream.Address),
            upstreamTimeout: TimeSpan.FromSeconds(1));
        try
        {
            using var client = new UdpClient(AddressFamily.InterNetwork);
            var allowed = TestDns.BuildQuery(0x0303, "slow.example");
            var blocked = TestDns.BuildQuery(0x0404, "blocked.example");
            var stopwatch = Stopwatch.StartNew();

            await client.SendAsync(allowed, worker.DnsEndpoint!);
            await client.SendAsync(blocked, worker.DnsEndpoint!);
            var first = await TestDns.ReceiveUdpAsync(client, ReplyTimeout);
            var second = await TestDns.ReceiveUdpAsync(client, ReplyTimeout);

            Assert.Equal(0x0404, TestDns.ReadUInt16(first, 0));
            Assert.Equal(0, TestDns.ResponseCode(first));
            Assert.Equal(0x0303, TestDns.ReadUInt16(second, 0));
            Assert.Equal(2, TestDns.ResponseCode(second));
            Assert.True(stopwatch.Elapsed < ReplyTimeout);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task BlockedQueries_FollowTheScopeAndRecordTheUser()
    {
        using var directory = new TemporaryDirectory();
        var options = CreateOptions(directory, upstream: "127.0.0.1:1");
        var worker = await StartAsync(options);
        try
        {
            // An exempt user at the computer: "adult" is not blocked for everyone, so the query is
            // relayed to the upstream, which is closed and makes it fail, and nothing is recorded.
            worker.SetScope(new FilterScope(false, ["malware"], "S-1-5-21-1-2-3-1001", "Mamma"));
            var relayed = await TestDns.QueryUdpAsync(
                worker.DnsEndpoint!,
                TestDns.BuildQuery(0x0c0c, "blocked.example"),
                ReplyTimeout);
            Assert.Equal(2, TestDns.ResponseCode(relayed));

            worker.SetScope(new FilterScope(true, [], "S-1-5-21-1-2-3-1002", "Marco"));
            var blocked = await TestDns.QueryUdpAsync(
                worker.DnsEndpoint!,
                TestDns.BuildQuery(0x0d0d, "blocked.example"),
                ReplyTimeout);
            Assert.Equal(0, TestDns.ResponseCode(blocked));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        var recorded = Assert.Single(await ReadRecordsAsync(options.Value.Tracking));
        Assert.Equal("S-1-5-21-1-2-3-1002", recorded.UserSid);
        Assert.Equal("Marco", recorded.UserName);
    }

    // The canaries of Firefox and of iCloud Private Relay.
    [Fact]
    public async Task Canaries_AreAnsweredAsMissingForEveryoneWithoutBeingRecorded()
    {
        using var directory = new TemporaryDirectory();
        using var upstream = new FakeUpstream(respond: true);
        var options = CreateOptions(directory, upstream.Address);
        var worker = await StartAsync(options);
        try
        {
            // Even an exempt user, for whom nothing else is blocked, gets the answer.
            worker.SetScope(new FilterScope(false, [], "S-1-5-21-1-2-3-1001", "Mamma"));
            foreach (var name in new[] { TrackingWorker.FirefoxCanaryDomain, "USE-Application-DNS.net", "mask.icloud.com", "MASK-H2.icloud.com" })
            {
                var answer = await TestDns.QueryUdpAsync(
                    worker.DnsEndpoint!,
                    TestDns.BuildQuery(0x0e0e, name),
                    ReplyTimeout);

                Assert.Equal(3, TestDns.ResponseCode(answer));
                Assert.Equal(0, TestDns.ReadUInt16(answer, 6));
            }

            worker.SetScope(new FilterScope(true, [], "S-1-5-21-1-2-3-1002", "Marco"));
            await TestDns.QueryUdpAsync(worker.DnsEndpoint!, TestDns.BuildQuery(0x0f0f, "blocked.example"), ReplyTimeout);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        Assert.Equal("blocked.example", Assert.Single(await ReadRecordsAsync(options.Value.Tracking)).Domain);
    }

    [Fact]
    public async Task HostNameUpstream_IsRejectedAndAllowedQueriesFail()
    {
        using var directory = new TemporaryDirectory();
        var worker = await StartAsync(CreateOptions(directory, upstream: "dns.google"));
        try
        {
            var answer = await TestDns.QueryUdpAsync(
                worker.DnsEndpoint!,
                TestDns.BuildQuery(0x0505, "allowed.example"),
                ReplyTimeout);

            Assert.Equal(2, TestDns.ResponseCode(answer));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task TruncatedTcpClient_IsDroppedAndTheProxyKeepsServing()
    {
        using var directory = new TemporaryDirectory();
        var worker = await StartAsync(CreateOptions(directory, upstream: "127.0.0.1:1"));
        try
        {
            using (var truncated = new TcpClient(AddressFamily.InterNetwork))
            {
                await truncated.ConnectAsync(worker.DnsEndpoint!);
                await truncated.GetStream().WriteAsync(new byte[] { 0x00, 0x40, 1, 2, 3 });
            }

            var query = TestDns.BuildQuery(0x0606, "blocked.example");
            var answer = await TestDns.QueryTcpAsync(worker.DnsEndpoint!, query, ReplyTimeout);

            Assert.True(DnsMessage.IsValidDnsResponse(query, answer));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    // With a fixed port, such as 53, another program holding its TCP side leaves DNS over UDP.
    [Fact]
    public async Task FixedPortWithTcpTaken_KeepsAnsweringOverUdp()
    {
        using var directory = new TemporaryDirectory();
        var (udp, tcp) = TestNetwork.BindUdpAndTcp();
        using var otherProgram = tcp;
        int port;
        using (udp)
        {
            port = ((IPEndPoint)udp.LocalEndPoint!).Port;
        }
        var settings = CreateSettings(directory, upstream: "127.0.0.1:1");
        settings.Tracking.DnsPort = port;
        var worker = await StartAsync(TestOptionsMonitor.Create(settings));
        try
        {
            var query = TestDns.BuildQuery(0x0c0c, "blocked.example");
            var answer = await TestDns.QueryUdpAsync(worker.DnsEndpoint!, query, ReplyTimeout);

            Assert.Equal(port, worker.DnsEndpoint!.Port);
            Assert.True(DnsMessage.IsValidDnsResponse(query, answer));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    // nftables sends the IPv6 queries of Linux to ::1, on the port of the IPv4 proxy.
    [Fact]
    public async Task IPv6Loopback_AnswersOverUdpAndTcpOnThePortOfIPv4()
    {
        if (!Socket.OSSupportsIPv6)
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var worker = await StartAsync(CreateOptions(directory, upstream: "127.0.0.1:1"), listenOnIPv6: true);
        try
        {
            var endpoint = Assert.IsType<IPEndPoint>(worker.DnsEndpointV6);
            Assert.Equal(IPAddress.IPv6Loopback, endpoint.Address);
            Assert.Equal(worker.DnsEndpoint!.Port, endpoint.Port);

            var query = TestDns.BuildQuery(0x1212, "blocked.example");
            foreach (var answer in new[]
                     {
                         await TestDns.QueryUdpAsync(endpoint, query, ReplyTimeout),
                         await TestDns.QueryTcpAsync(endpoint, query, ReplyTimeout)
                     })
            {
                Assert.True(DnsMessage.IsValidDnsResponse(query, answer));
                Assert.Equal(1, TestDns.ReadUInt16(answer, 6));
            }
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    // A computer without IPv6, or with its port taken, keeps the IPv4 proxy.
    [Fact]
    public async Task IPv6PortTaken_KeepsAnsweringOverIPv4()
    {
        if (!Socket.OSSupportsIPv6)
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        using var otherProgram = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp);
        otherProgram.Bind(new IPEndPoint(IPAddress.IPv6Loopback, 0));
        var settings = CreateSettings(directory, upstream: "127.0.0.1:1");
        settings.Tracking.DnsPort = ((IPEndPoint)otherProgram.LocalEndPoint!).Port;
        var worker = await StartAsync(TestOptionsMonitor.Create(settings), listenOnIPv6: true);
        try
        {
            var query = TestDns.BuildQuery(0x1313, "blocked.example");
            var answer = await TestDns.QueryUdpAsync(worker.DnsEndpoint!, query, ReplyTimeout);

            Assert.Null(worker.DnsEndpointV6);
            Assert.True(DnsMessage.IsValidDnsResponse(query, answer));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task ReceiveExactlyAsync_ReturnsFalseWhenThePeerClosesEarly()
    {
        using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.Listen(1);
        using var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await client.ConnectAsync(listener.LocalEndPoint!);
        using var server = await listener.AcceptAsync();

        await client.SendAsync(new byte[] { 1, 2, 3 }, SocketFlags.None);
        client.Shutdown(SocketShutdown.Send);

        var completed = await TrackingWorker
            .ReceiveExactlyAsync(server, new byte[10], CancellationToken.None)
            .WaitAsync(ReplyTimeout);

        Assert.False(completed);
    }

    [Fact]
    public async Task DisabledTracking_StillAnswersQueriesWithoutCreatingTheDatabase()
    {
        using var directory = new TemporaryDirectory();
        var options = CreateOptions(directory, upstream: "127.0.0.1:1", trackingEnabled: false);
        var worker = await StartAsync(options);
        try
        {
            var query = TestDns.BuildQuery(0x0707, "blocked.example");
            var answer = await TestDns.QueryUdpAsync(worker.DnsEndpoint!, query, ReplyTimeout);

            Assert.True(DnsMessage.IsValidDnsResponse(query, answer));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        Assert.False(File.Exists(options.Value.Tracking.DatabasePath));
    }

    [Fact]
    public async Task StopAsync_PersistsEveryPendingRecord()
    {
        using var directory = new TemporaryDirectory();
        var options = CreateOptions(directory, upstream: "127.0.0.1:1");
        var worker = new TrackingWorker(NullLogger<TrackingWorker>.Instance, options);
        var timestamp = DateTimeOffset.UtcNow;
        for (var index = 0; index < 2_500; index++)
        {
            Assert.True(worker.TryEnqueue(new TrackingRecord(
                timestamp,
                $"site{index}.blocked.example",
                "adult",
                TrackingWorker.BlockedSource,
                true)));
        }

        await worker.StartAsync(CancellationToken.None);
        Assert.True(await worker.DnsProxyReady.WaitAsync(ReplyTimeout));
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal(2_500, (await ReadRecordsAsync(options.Value.Tracking)).Count);
    }

    [Fact]
    public async Task SavedSettings_SwitchTheUpstreamAndEnableRecordingWithoutRestarting()
    {
        using var directory = new TemporaryDirectory();
        using var upstream = new FakeUpstream(respond: true);
        var options = CreateOptions(directory, upstream: "dns.google", trackingEnabled: false);
        var worker = await StartAsync(options);
        try
        {
            var allowed = TestDns.BuildQuery(0x0808, "allowed.example");
            var failed = await TestDns.QueryUdpAsync(worker.DnsEndpoint!, allowed, ReplyTimeout);
            Assert.Equal(2, TestDns.ResponseCode(failed));

            options.Set(CreateSettings(directory, upstream.Address, trackingEnabled: true));

            var relayed = await TestDns.QueryUdpAsync(worker.DnsEndpoint!, allowed, ReplyTimeout);
            Assert.Equal(TestDns.BuildUpstreamAnswer(allowed), relayed);
            Assert.True(await WaitUntilAsync(() => File.Exists(options.Value.Tracking.DatabasePath)));
            await TestDns.QueryUdpAsync(
                worker.DnsEndpoint!,
                TestDns.BuildQuery(0x0909, "blocked.example"),
                ReplyTimeout);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        var recorded = await ReadRecordsAsync(options.Value.Tracking);
        Assert.Equal("blocked.example", Assert.Single(recorded).Domain);
    }

    [Fact]
    public async Task SavedSettings_MoveTheDatabaseWithoutRestarting()
    {
        using var directory = new TemporaryDirectory();
        var options = CreateOptions(directory, upstream: "127.0.0.1:1");
        var original = options.Value.Tracking;
        var worker = await StartAsync(options);
        try
        {
            Assert.True(await WaitUntilAsync(() => File.Exists(original.DatabasePath)));

            options.Set(CreateSettings(directory, "127.0.0.1:1", databaseName: "moved.db"));

            Assert.True(await WaitUntilAsync(() => File.Exists(directory.Combine("moved.db"))));
            await TestDns.QueryUdpAsync(
                worker.DnsEndpoint!,
                TestDns.BuildQuery(0x0a0a, "blocked.example"),
                ReplyTimeout);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        Assert.Single(await ReadRecordsAsync(options.Value.Tracking));
        Assert.Empty(await ReadRecordsAsync(original));
    }

    // End to end through the real service host and file watcher. Hosts file, tracking and
    // category downloads are disabled, and the proxy listens on an ephemeral port, so the
    // machine is never modified.
    [Fact]
    public async Task SavingTheSettingsFile_ReconfiguresTheRunningService()
    {
        using var directory = new TemporaryDirectory();
        using var upstream = new FakeUpstream(respond: true);
        var settingsPath = directory.Combine(AppConfiguration.SettingsFileName);
        await File.WriteAllTextAsync(settingsPath, BuildServiceSettings("first.example", "dns.google"));
        var builder = AppConfiguration.CreateHostBuilder([], directory.Path);
        builder.Logging.ClearProviders();
        using var host = builder.Build();
        var worker = host.Services.GetRequiredService<TrackingWorker>();

        await host.StartAsync();
        try
        {
            Assert.True(await worker.DnsProxyReady.WaitAsync(ReplyTimeout));
            Assert.True(await WaitUntilAsync(() => worker.FindCategory("first.example") is not null));

            // Saved exactly like the UI does: a temporary file atomically replaces the settings.
            await File.WriteAllTextAsync(
                settingsPath + ".tmp",
                BuildServiceSettings("second.example", upstream.Address));
            File.Move(settingsPath + ".tmp", settingsPath, overwrite: true);

            Assert.True(await WaitUntilAsync(() => worker.FindCategory("second.example") is not null));
            Assert.Null(worker.FindCategory("first.example"));
            var query = TestDns.BuildQuery(0x0b0b, "first.example");
            var expected = TestDns.BuildUpstreamAnswer(query);
            Assert.Equal(expected, await QueryUntilAsync(worker.DnsEndpoint!, query, expected));
        }
        finally
        {
            await host.StopAsync();
        }
    }

    private static string BuildServiceSettings(string blockedDomain, string upstream)
    {
        return $$"""
            {
              "ParentalControl": {
                "BlockedDomains": [ "{{blockedDomain}}" ],
                "UpdateHostsFile": false,
                "Tracking": { "Enabled": false, "DnsPort": 0, "UpstreamDns": "{{upstream}}" }
              }
            }
            """;
    }

    // The block list and the upstream are reconfigured by two independent listeners.
    private static async Task<byte[]> QueryUntilAsync(
        IPEndPoint server,
        byte[] query,
        byte[] expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var answer = await TestDns.QueryUdpAsync(server, query, ReplyTimeout);
            if (answer.AsSpan().SequenceEqual(expected) || DateTime.UtcNow >= deadline)
            {
                return answer;
            }
            await Task.Delay(50);
        }
    }

    private static TestOptionsMonitor<ProtectionOptions> CreateOptions(
        TemporaryDirectory directory,
        string upstream,
        bool trackingEnabled = true)
    {
        return TestOptionsMonitor.Create(CreateSettings(directory, upstream, trackingEnabled));
    }

    private static ProtectionOptions CreateSettings(
        TemporaryDirectory directory,
        string upstream,
        bool trackingEnabled = true,
        string databaseName = "tracking.db")
    {
        return new ProtectionOptions
        {
            Tracking = new TrackingOptions
            {
                Enabled = trackingEnabled,
                DnsPort = 0,
                UpstreamDns = upstream,
                DatabasePath = directory.Combine(databaseName),
                BackupDirectory = directory.Combine("backups"),
                FlushIntervalSeconds = 5
            }
        };
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                return false;
            }
            await Task.Delay(20);
        }
        return true;
    }

    private static async Task<TrackingWorker> StartAsync(
        TestOptionsMonitor<ProtectionOptions> options,
        TimeSpan? upstreamTimeout = null,
        bool listenOnIPv6 = false)
    {
        var worker = new TrackingWorker(NullLogger<TrackingWorker>.Instance, options)
        {
            UpstreamTimeout = upstreamTimeout ?? TimeSpan.FromSeconds(2),
            ListenOnIPv6Loopback = listenOnIPv6
        };
        worker.UpdateBlockedDomains(BlockedDomainMap.FromCategories(new Dictionary<string, string>
        {
            ["blocked.example"] = "adult"
        }));
        await worker.StartAsync(CancellationToken.None);
        Assert.True(await worker.DnsProxyReady.WaitAsync(ReplyTimeout));
        return worker;
    }

    private static async Task<IReadOnlyCollection<TrackingRecord>> ReadRecordsAsync(
        TrackingOptions tracking)
    {
        await using var store = new SQLiteTrackingStore(tracking);
        Assert.True(await store.OpenReadOnlyAsync());
        return await store.ReadRecentAttemptsAsync(DateTimeOffset.UtcNow.AddDays(-1));
    }

    // A loopback resolver listening on the same ephemeral port over UDP and TCP.
    private sealed class FakeUpstream : IDisposable
    {
        private readonly Socket _udp;
        private readonly Socket _tcp;
        private readonly CancellationTokenSource _stop = new();

        public FakeUpstream(bool respond)
        {
            (_udp, _tcp) = TestNetwork.BindUdpAndTcp();
            Address = $"127.0.0.1:{((IPEndPoint)_udp.LocalEndPoint!).Port}";
            if (respond)
            {
                _ = ServeUdpAsync();
                _ = ServeTcpAsync();
            }
        }

        public string Address { get; }

        private async Task ServeUdpAsync()
        {
            var buffer = new byte[4096];
            try
            {
                while (true)
                {
                    var received = await _udp.ReceiveFromAsync(
                        buffer,
                        SocketFlags.None,
                        new IPEndPoint(IPAddress.Any, 0),
                        _stop.Token);
                    await _udp.SendToAsync(
                        TestDns.BuildUpstreamAnswer(buffer.AsSpan(0, received.ReceivedBytes)),
                        SocketFlags.None,
                        received.RemoteEndPoint);
                }
            }
            catch (Exception exception) when (
                exception is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                // Stopped with the fixture.
            }
        }

        private async Task ServeTcpAsync()
        {
            try
            {
                while (true)
                {
                    using var client = await _tcp.AcceptAsync(_stop.Token);
                    var length = new byte[2];
                    await TrackingWorker.ReceiveExactlyAsync(client, length, _stop.Token);
                    var query = new byte[BinaryPrimitives.ReadUInt16BigEndian(length)];
                    await TrackingWorker.ReceiveExactlyAsync(client, query, _stop.Token);
                    var answer = TestDns.BuildUpstreamAnswer(query);
                    var framed = new byte[answer.Length + 2];
                    BinaryPrimitives.WriteUInt16BigEndian(framed, (ushort)answer.Length);
                    answer.CopyTo(framed, 2);
                    await client.SendAsync(framed, SocketFlags.None);
                }
            }
            catch (Exception exception) when (
                exception is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                // Stopped with the fixture.
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _udp.Dispose();
            _tcp.Dispose();
            _stop.Dispose();
        }
    }
}
