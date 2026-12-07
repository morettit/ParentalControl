using ParentalControl.Tracking;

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
