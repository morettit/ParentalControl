using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Platform;

namespace ParentalControl.Linux;

// Every DNS query of a process that does not run as root goes to the local filter, whatever
// resolver sends it (glibc, systemd-resolved, dnsmasq, the own client of a browser), and DNS over
// TLS or QUIC on port 853 is refused. The protection runs as root, so its own queries to the
// upstream server are left alone. The table does not survive a restart of the computer: the
// service loads it at every start (DnsRedirectWorker), and only the removal takes it away.
public sealed class NftablesDnsRedirect(ICommandRunner commands, string stateDirectory) : ISystemDnsRedirect
{
    public const string Nft = "/usr/sbin/nft";
    public const string Table = "parentalcontrol";
    public const string RulesFileName = "dns-redirect.nft";

    // Declaring, deleting and defining the table in one file replaces it atomically, also when
    // it is not loaded yet. nft refuses the carriage returns that a source file of Windows would
    // leave in the text. -100 is the priority dstnat: nftables 1.0.2 of Ubuntu 22.04 refuses that
    // name in the output hook, while later versions accept it and list -100 with it.
    public static string BuildRuleset(int dnsPort)
    {
        return $$"""
            table inet {{Table}}
            delete table inet {{Table}}
            table inet {{Table}} {
                chain redirect_dns {
                    type nat hook output priority -100; policy accept;
                    meta skuid 0 return
                    meta l4proto { tcp, udp } th dport 53 redirect to :{{dnsPort}}
                }
                chain refuse_encrypted_dns {
                    type filter hook output priority filter; policy accept;
                    meta skuid 0 return
                    # A TCP reset answers at once; an ICMP reject made each attempt wait about 1 s.
                    meta l4proto tcp th dport 853 reject with tcp reset
                    meta l4proto udp th dport 853 reject
                }
            }

            """.ReplaceLineEndings("\n");
    }

    public string RulesPath => Path.Combine(stateDirectory, RulesFileName);

    public async Task ApplyAsync(TrackingOptions tracking, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(stateDirectory);
        await File.WriteAllTextAsync(RulesPath, BuildRuleset(tracking.DnsPort), cancellationToken);
        var loaded = await commands.RunAsync(Nft, ["-f", RulesPath], cancellationToken);
        if (loaded.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"nft could not load the table {Table}: {loaded.StandardError.Trim()}");
        }
    }

    // A table that is not loaded is already removed.
    public async Task RemoveAsync(CancellationToken cancellationToken = default)
    {
        await commands.RunAsync(Nft, ["delete", "table", "inet", Table], cancellationToken);
        File.Delete(RulesPath);
    }

    public async Task<bool> IsAppliedAsync(CancellationToken cancellationToken = default)
    {
        return (await commands.RunAsync(Nft, ["list", "table", "inet", Table], cancellationToken)).ExitCode == 0;
    }
}
