using ParentalControl.Tracking;

namespace ParentalControl.Tests;

public sealed class DnsTrackingSecurityTests
{
    [Fact]
    public void IsValidDnsResponse_AcceptsMatchingTransactionAndQuestion()
    {
        var request = TestDns.BuildQuery(0x1234, "example.com");
        var response = (byte[])request.Clone();
        response[2] = 0x81;
        response[3] = 0x80;

        Assert.True(DnsMessage.IsValidDnsResponse(request, response));
    }

    [Fact]
    public void IsValidDnsResponse_RejectsWrongTransactionId()
    {
        var request = TestDns.BuildQuery(0x1234, "example.com");
        var response = TestDns.BuildUpstreamAnswer(request);
        response[0] = 0x56;
        response[1] = 0x78;

        Assert.False(DnsMessage.IsValidDnsResponse(request, response));
    }

    [Fact]
    public void IsValidDnsResponse_RejectsWrongQuestion()
    {
        var request = TestDns.BuildQuery(0x1234, "example.com");
        var response = TestDns.BuildUpstreamAnswer(
            TestDns.BuildQuery(0x1234, "other.example"));

        Assert.False(DnsMessage.IsValidDnsResponse(request, response));
    }

    [Fact]
    public void BuildFailureDnsResponse_SetsServerFailureRcode()
    {
        var request = TestDns.BuildQuery(0xabcd, "example.com");
        var response = DnsMessage.BuildFailureDnsResponse(request);

        Assert.Equal(request[0], response[0]);
        Assert.Equal(request[1], response[1]);
        Assert.NotEqual(0, response[2] & 0x80);
        Assert.Equal(0x02, response[3] & 0x0f);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void IsValidDnsResponse_RejectsMalformedPackets(int length)
    {
        var packet = new byte[length];
        Assert.False(DnsMessage.IsValidDnsResponse(packet, packet));
        Assert.Empty(DnsMessage.BuildFailureDnsResponse(packet));
    }

    [Fact]
    public void IsValidDnsResponse_RejectsMalformedQuestionAndCompressionPointer()
    {
        var request = TestDns.BuildQuery(0x1234, "example.com");
        var truncated = request.AsSpan(0, 13).ToArray();
        var pointer = (byte[])request.Clone();
        pointer[12] = 0xc0;

        Assert.False(DnsMessage.IsValidDnsResponse(truncated, truncated));
        Assert.False(DnsMessage.IsValidDnsResponse(pointer, pointer));
    }
}
