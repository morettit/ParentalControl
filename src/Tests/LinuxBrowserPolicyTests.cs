using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using ParentalControl.Configuration;
using ParentalControl.Linux;
using ParentalControl.Management;

namespace ParentalControl.Tests;

// The browser policies of Linux (M12), in a folder that stands for the root of the computer.
public sealed class LinuxBrowserPolicyTests : IDisposable
{
    private static readonly string Kid = UnixAccounts.SidFor(1001);
    private static readonly string Parent = UnixAccounts.SidFor(1000);

    private readonly TemporaryDirectory _root = new();
    private readonly TemporaryDirectory _state = new();

    public void Dispose()
    {
        _root.Dispose();
        _state.Dispose();
    }

    [Fact]
    public void Lock_TurnsOffTheSecureDnsOfEveryBrowser()
    {
        var policies = Create();

        var status = policies.Refresh(new UserFilterOptions(), [Kid, null]);

        foreach (var managed in LinuxBrowserPolicies.ManagedFiles)
        {
            var file = OnDisk(managed.Directory + "/parentalcontrol.json");
            Assert.Equal(managed.Content, File.ReadAllText(file));
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal((UnixFileMode)0b110_100_100, File.GetUnixFileMode(file));
                Assert.Equal((UnixFileMode)0b111_101_101, File.GetUnixFileMode(Path.GetDirectoryName(file)!));
            }
        }
        Assert.Contains("\"TorDisabled\": true", File.ReadAllText(OnDisk("/etc/brave/policies/managed/parentalcontrol.json")), StringComparison.Ordinal);
        Assert.Equal(
            """{"policies":{"DNSOverHTTPS":{"Enabled":false,"Locked":true}}}""",
            JsonNode.Parse(File.ReadAllText(OnDisk(LinuxBrowserPolicies.FirefoxPolicies)))!.ToJsonString());
        Assert.Equal([Kid], status.Users);
        Assert.Empty(status.Failed);
    }

    // Firefox reads one policies.json, which may hold the policies of the administrator too.
    [Fact]
    public void Firefox_KeepsThePoliciesOfTheAdministratorAndGetsItsValueBack()
    {
        var file = OnDisk(LinuxBrowserPolicies.FirefoxPolicies);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        const string original = """{ "policies": { "DisableTelemetry": true, "DNSOverHTTPS": { "Enabled": true, "ProviderURL": "https://dns.example/query" } } }""";
        File.WriteAllText(file, original);
        var policies = Create();

        policies.Refresh(new UserFilterOptions(), [Kid]);
        // A second check changes nothing: the value to put back stays the one of the administrator.
        policies.Refresh(new UserFilterOptions(), [Kid]);
        var locked = JsonNode.Parse(File.ReadAllText(file))!["policies"]!;
        Assert.True(locked["DisableTelemetry"]!.GetValue<bool>());
        Assert.False(locked["DNSOverHTTPS"]!["Enabled"]!.GetValue<bool>());

        var cleanup = policies.RemoveAll();

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(original), JsonNode.Parse(File.ReadAllText(file))));
        Assert.Equal(LinuxBrowserPolicies.ManagedFiles.Count + 1, cleanup.Cleaned);
        Assert.Empty(cleanup.Failed);
    }

    [Fact]
    public void Unlock_LeavesTheComputerAsItWas()
    {
        Directory.CreateDirectory(OnDisk("/etc/opt"));
        var policies = Create();
        policies.Refresh(new UserFilterOptions(), [Kid]);

        var status = policies.Refresh(new UserFilterOptions { LockBrowsers = false }, [Kid]);

        Assert.Empty(status.Users);
        Assert.Empty(status.Failed);
        Assert.Equal(["etc", Path.Combine("etc", "opt")], Directory
            .GetFileSystemEntries(_root.Path, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(_root.Path, path))
            .Order(StringComparer.Ordinal));
    }

    // The lock applies to every account; the status names the filtered accounts signed in.
    [Fact]
    public void Status_NamesTheFilteredAccountsThatAreSignedIn()
    {
        var users = new UserFilterOptions { Exempt = [new ExemptUserOptions { Sid = Parent, Name = "Mamma" }] };

        var status = Create().Refresh(users, [Parent, Kid, Kid]);

        Assert.Equal([Kid], status.Users);
    }

    // A policies.json that is not valid JSON belongs to someone else: it is never overwritten,
    // and the accounts are reported as not locked.
    [Fact]
    public void Firefox_NeverOverwritesAFileItCannotRead()
    {
        var file = OnDisk(LinuxBrowserPolicies.FirefoxPolicies);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "{ broken");

        var status = Create().Refresh(new UserFilterOptions(), [Kid]);

        Assert.Equal("{ broken", File.ReadAllText(file));
        Assert.Empty(status.Users);
        Assert.Equal([Kid], status.Failed);
        Assert.True(File.Exists(OnDisk("/etc/opt/chrome/policies/managed/parentalcontrol.json")));
    }

    [Fact]
    public void Status_ReportsTheInstalledBrowsersAndThoseWithoutPolicies()
    {
        Directory.CreateDirectory(OnDisk("/opt/google/chrome"));
        Directory.CreateDirectory(OnDisk("/usr/lib/x86_64-linux-gnu/opera"));
        Directory.CreateDirectory(OnDisk("/var/lib/flatpak/app/org.chromium.Chromium"));
        Directory.CreateDirectory(OnDisk("/snap/bin"));
        File.WriteAllText(OnDisk("/snap/bin/firefox"), "");

        var status = Create().Refresh(new UserFilterOptions(), [Kid]);

        Assert.Equal(["Chrome", "Chromium (Flatpak)", "Firefox", "Opera"], status.Browsers);
        Assert.Equal(["Chromium (Flatpak)", "Opera"], status.Unmanaged);
    }

    // The Flatpak of Firefox reads only the policies of its system extension.
    [Fact]
    public void Firefox_FlatpakGetsThePoliciesInItsExtension()
    {
        Directory.CreateDirectory(OnDisk("/var/lib/flatpak/app/org.mozilla.firefox"));
        var policies = Create();

        policies.Refresh(new UserFilterOptions(), [Kid]);

        var extension = OnDisk(LinuxBrowserPolicies.FirefoxFlatpakPolicies(RuntimeInformation.OSArchitecture));
        Assert.Contains("DNSOverHTTPS", File.ReadAllText(extension), StringComparison.Ordinal);
        policies.RemoveAll();
        Assert.False(File.Exists(extension));
        Assert.Equal(
            "/var/lib/flatpak/extension/org.mozilla.firefox.systemconfig/aarch64/stable/policies/policies.json",
            LinuxBrowserPolicies.FirefoxFlatpakPolicies(Architecture.Arm64));
    }

    private LinuxBrowserPolicies Create()
    {
        return new LinuxBrowserPolicies(
            _root.Path,
            _state.Combine("browser-policies.json"),
            NullLogger<LinuxBrowserPolicies>.Instance);
    }

    private string OnDisk(string path)
    {
        return Path.Combine(_root.Path, path.TrimStart('/'));
    }
}
