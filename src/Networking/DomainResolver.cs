using System.Net;

namespace ParentalControl.Networking;

public static class DomainResolver
{
    public static async Task<IReadOnlyCollection<IPAddress>> ResolveAsync(IEnumerable<string> domains)
    {
        var addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var domain in domains)
        {
            foreach (var candidate in new[] { domain, "www." + domain })
            {
                try
                {
                    var ipAddresses = await Dns.GetHostAddressesAsync(candidate);
                    foreach (var address in ipAddresses)
                    {
                        addresses.Add(address.ToString());
                    }
                }
                catch
                {
                    // DNS may temporarily be unavailable or the domain may not have that host.
                }
            }
        }

        return addresses.Select(IPAddress.Parse).ToArray();
    }
}
