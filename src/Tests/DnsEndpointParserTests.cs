using System.Net;
using ParentalControl.Configuration;

namespace ParentalControl.Tests;

public sealed class DnsEndpointParserTests
{
    [Theory]
    [InlineData("1.1.1.1", "1.1.1.1:53")]
    [InlineData(" 9.9.9.9:5353 ", "9.9.9.9:5353")]
    [InlineData("2606:4700::1111", "[2606:4700::1111]:53")]
    [InlineData("[2606:4700::1111]:5353", "[2606:4700::1111]:5353")]
    [InlineData("[::1]", "[::1]:53")]
    public void TryParse_AcceptsIpAddressesWithOptionalPort(string value, string expected)
    {
        Assert.True(DnsEndpointParser.TryParse(value, out var endpoint));
        Assert.Equal(IPEndPoint.Parse(expected), endpoint);
    }

    [Theory]
    [InlineData("")]
    [InlineData("dns.google")]
    [InlineData("1")]
    [InlineData("1.2.3")]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("1.1.1.1:0")]
    [InlineData("1.1.1.1:99999")]
    [InlineData("[::1]:0")]
    [InlineData("[1.1.1.1]:53")]
    public void TryParse_RejectsHostNamesLegacyFormsAndUnspecifiedAddresses(string value)
    {
        Assert.False(DnsEndpointParser.TryParse(value, out var endpoint));
        Assert.Null(endpoint);
    }
}
