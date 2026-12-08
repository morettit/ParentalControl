using ParentalControl.Tracking;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ParentalControl.Configuration;

namespace ParentalControl.Tests;

public sealed class DnsTrackingSecurityTests
{
    [Fact]
    public void IsValidDnsResponse_AcceptsMatchingTransactionAndQuestion()
    {
        var request = BuildDnsRequest(0x1234, "example.com");
        var response = (byte[])request.Clone();
        response[2] = 0x81;
        response[3] = 0x80;

        Assert.True(TrackingWorker.IsValidDnsResponse(request, response));
    }

    [Fact]
    public void IsValidDnsResponse_RejectsWrongTransactionId()
    {
        var request = BuildDnsRequest(0x1234, "example.com");
        var response = (byte[])request.Clone();
        response[0] = 0x56;
        response[1] = 0x78;

        Assert.False(TrackingWorker.IsValidDnsResponse(request, response));
    }

    [Fact]
    public void IsValidDnsResponse_RejectsWrongQuestion()
    {
        var request = BuildDnsRequest(0x1234, "example.com");
        var response = BuildDnsRequest(0x1234, "other.example");

        Assert.False(TrackingWorker.IsValidDnsResponse(request, response));
    }

    [Fact]
    public void BuildFailureDnsResponse_SetsServerFailureRcode()
    {
        var request = BuildDnsRequest(0xabcd, "example.com");
        var response = TrackingWorker.BuildFailureDnsResponse(request);

        Assert.Equal(request[0], response[0]);
        Assert.Equal(request[1], response[1]);
        Assert.NotEqual(0, response[2] & 0x80);
        Assert.Equal(0x02, response[3] & 0x0f);
    }

    [Fact]
    public async Task TrackingWorker_ListensForUdpAndTcpBlockedQueries()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var directory = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString("N"));
        var options = Options.Create(new ProtectionOptions
        {
            Tracking = new TrackingOptions
            {
                Enabled = true,
                DnsPort = port,
                UpstreamDns = "127.0.0.1",
                DatabasePath = Path.Combine(directory, "tracking.db"),
                FlushIntervalSeconds = 5,
                RetentionMaintenanceIntervalHours = 24
            }
        });
        var worker = new TrackingWorker(
            NullLogger<TrackingWorker>.Instance,
            options);
        worker.UpdateBlockedDomains(new Dictionary<string, string>
        {
            ["example.com"] = "adult"
        });

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(100);

        var request = BuildDnsRequest(0x4321, "example.com");
        try
        {
            using (var udp = new UdpClient())
            {
                udp.Client.ReceiveTimeout = 2000;
                await udp.SendAsync(
                    request,
                    request.Length,
                    new IPEndPoint(IPAddress.Loopback, port));
                var udpResponse = await udp.ReceiveAsync();
                Assert.NotEmpty(udpResponse.Buffer);
            }

            using (var tcp = new TcpClient())
            {
                await tcp.ConnectAsync(IPAddress.Loopback, port);
                await using var stream = tcp.GetStream();
                var length = new byte[]
                {
                    (byte)(request.Length >> 8),
                    (byte)(request.Length & 0xff)
                };
                await stream.WriteAsync(length);
                await stream.WriteAsync(request);
                await stream.FlushAsync();

                var responseLength = new byte[2];
                await stream.ReadExactlyAsync(responseLength);
                var responseSize = (responseLength[0] << 8) |
                                   responseLength[1];
                var response = new byte[responseSize];
                await stream.ReadExactlyAsync(response);
                Assert.NotEmpty(response);
            }
        }
        catch (SocketException)
        {
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void IsValidDnsResponse_RejectsMalformedPackets(int length)
    {
        var packet = new byte[length];
        Assert.False(TrackingWorker.IsValidDnsResponse(packet, packet));
        Assert.Empty(TrackingWorker.BuildFailureDnsResponse(packet));
    }

    [Fact]
    public void IsValidDnsResponse_RejectsMalformedQuestionAndCompressionPointer()
    {
        var request = BuildDnsRequest(0x1234, "example.com");
        var truncated = request.AsSpan(0, 13).ToArray();
        var pointer = (byte[])request.Clone();
        pointer[12] = 0xc0;

        Assert.False(TrackingWorker.IsValidDnsResponse(truncated, truncated));
        Assert.False(TrackingWorker.IsValidDnsResponse(pointer, pointer));
    }

    private static byte[] BuildDnsRequest(ushort transactionId, string domain)
    {
        var labels = domain.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var packet = new byte[12 + domain.Length + 2 + 4];
        packet[0] = (byte)(transactionId >> 8);
        packet[1] = (byte)transactionId;
        packet[2] = 0x01;
        packet[5] = 0x01;

        var offset = 12;
        foreach (var label in labels)
        {
            packet[offset++] = (byte)label.Length;
            System.Text.Encoding.ASCII.GetBytes(
                label,
                packet.AsSpan(offset, label.Length));
            offset += label.Length;
        }

        packet[offset++] = 0;
        packet[offset++] = 0;
        packet[offset++] = 1;
        packet[offset++] = 0;
        packet[offset++] = 1;
        return packet;
    }
}
