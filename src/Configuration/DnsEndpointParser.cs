using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace ParentalControl.Configuration;

public static class DnsEndpointParser
{
    public const int DefaultPort = 53;

    // Accepts "1.1.1.1", "1.1.1.1:5353", "2606:4700::1111" or "[2606:4700::1111]:53".
    // Host names are rejected: the upstream resolver cannot itself be resolved by name.
    public static bool TryParse(string? value, [NotNullWhen(true)] out IPEndPoint? endpoint)
    {
        endpoint = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var text = value.Trim();
        if (text.StartsWith('['))
        {
            // IPAddress.TryParse accepts "[addr]:port" but silently drops the port, so the
            // bracketed form is always parsed as an endpoint.
            if (!IPEndPoint.TryParse(text, out var bracketed) ||
                bracketed.AddressFamily != AddressFamily.InterNetworkV6)
            {
                return false;
            }
            if (text.EndsWith(']'))
            {
                endpoint = new IPEndPoint(bracketed.Address, DefaultPort);
            }
            else if (bracketed.Port > 0)
            {
                endpoint = bracketed;
            }
            else
            {
                return false;
            }
        }
        else if (IPAddress.TryParse(text, out var address))
        {
            if (!IsStrictAddress(text, address))
            {
                return false;
            }
            endpoint = new IPEndPoint(address, DefaultPort);
        }
        else if (IPEndPoint.TryParse(text, out var parsed) &&
                 parsed.Port > 0 &&
                 parsed.AddressFamily == AddressFamily.InterNetwork &&
                 IsStrictAddress(text[..text.LastIndexOf(':')], parsed.Address))
        {
            endpoint = parsed;
        }
        else
        {
            return false;
        }

        if (endpoint.Address.Equals(IPAddress.Any) ||
            endpoint.Address.Equals(IPAddress.IPv6Any))
        {
            endpoint = null;
            return false;
        }
        return true;
    }

    private static bool IsStrictAddress(string text, IPAddress address)
    {
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return true;
        }

        // IPAddress.TryParse also accepts legacy forms such as "1" or "1.2"; require a dotted quad.
        var parts = text.Split('.');
        return parts.Length == 4 &&
               parts.All(part => part.Length is > 0 and <= 3 && part.All(char.IsAsciiDigit));
    }
}
