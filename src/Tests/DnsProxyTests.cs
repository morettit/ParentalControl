using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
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

    private static IOptions<ProtectionOptions> CreateOptions(
        TemporaryDirectory directory,
        string upstream,
        bool trackingEnabled = true)
    {
        return Options.Create(new ProtectionOptions
        {
            Tracking = new TrackingOptions
            {
                Enabled = trackingEnabled,
                DnsPort = 0,
                UpstreamDns = upstream,
                DatabasePath = directory.Combine("tracking.db"),
                BackupDirectory = directory.Combine("backups"),
                FlushIntervalSeconds = 5
            }
        });
    }

    private static async Task<TrackingWorker> StartAsync(
        IOptions<ProtectionOptions> options,
        TimeSpan? upstreamTimeout = null)
    {
        var worker = new TrackingWorker(NullLogger<TrackingWorker>.Instance, options)
        {
            UpstreamTimeout = upstreamTimeout ?? TimeSpan.FromSeconds(2)
        };
        worker.UpdateBlockedDomains(new Dictionary<string, string>
        {
            ["blocked.example"] = "adult"
        });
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
        private readonly Socket _udp = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        private readonly Socket _tcp = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        private readonly CancellationTokenSource _stop = new();

        public FakeUpstream(bool respond)
        {
            _udp.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            var port = ((IPEndPoint)_udp.LocalEndPoint!).Port;
            _tcp.Bind(new IPEndPoint(IPAddress.Loopback, port));
            _tcp.Listen(8);
            Address = $"127.0.0.1:{port}";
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
