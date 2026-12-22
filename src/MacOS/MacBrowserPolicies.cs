using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using ParentalControl.Application;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Platform;
using ParentalControl.Windows;

namespace ParentalControl.MacOS;

// The secure DNS of the browsers, turned off (M17). As on Linux, the policies of macOS apply to
// every account: they only take away the encrypted DNS. Firefox reads its policies from the
// preferences of the system, which defaults changes; the values it had are kept and put back.
// The Chromium-based browsers apply mandatory policies only from a configuration profile, which no
// tool can install (D5): the protection writes it next to its settings, the parents approve it
// once in System Settings, and until then status.json reports these browsers as not managed.
public sealed partial class MacBrowserPolicies(
    ICommandRunner commands,
    string stateDirectory,
    string applicationsDirectory,
    ILogger<MacBrowserPolicies> logger) : IBrowserPolicyEnforcer
{
    public const string Defaults = "/usr/bin/defaults";
    public const string Profiles = "/usr/bin/profiles";
    public const string ApplicationsDirectory = "/Applications";
    public const string FirefoxDomain = "/Library/Preferences/org.mozilla.firefox";
    public const string ProfileIdentifier = "io.github.morettit.parentalcontrol.browsers";
    public const string ProfileFileName = "ParentalControl-Browsers.mobileconfig";
    public const string ProfileName = "ParentalControl";
    public const string ApprovalPlace = "System Settings > General > Device Management";

    private const UnixFileMode Readable =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    // A profile is approved by hand, rarely: a check a minute is enough.
    private static readonly TimeSpan ProfileCheckInterval = TimeSpan.FromMinutes(1);

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private DateTimeOffset _profileCheckedAt = DateTimeOffset.MinValue;
    private bool _profileInstalled;
    private bool _failing;

    // DNSOverHTTPS = { Enabled = false, Locked = true } as defaults spells it, with the enterprise
    // policies of Firefox turned on.
    public static IReadOnlyList<(string Key, bool Value)> FirefoxKeys { get; } =
    [
        ("EnterprisePoliciesEnabled", true),
        ("DNSOverHTTPS__Enabled", false),
        ("DNSOverHTTPS__Locked", true)
    ];

    // The payload of each Chromium-based browser in the profile; Brave also loses its Tor windows.
    public static IReadOnlyList<(string Browser, string Domain, bool DisableTor)> ChromiumPayloads { get; } =
    [
        (BrowserPolicies.Chrome, "com.google.Chrome", false),
        (BrowserPolicies.Edge, "com.microsoft.Edge", false),
        (BrowserPolicies.Chromium, "org.chromium.Chromium", false),
        (BrowserPolicies.Brave, "com.brave.Browser", true),
        (BrowserPolicies.Vivaldi, "com.vivaldi.Vivaldi", false)
    ];

    // Where each browser is found installed, for status.json.
    public static IReadOnlyList<(string Browser, string Bundle)> Installations { get; } =
    [
        (BrowserPolicies.Chrome, "Google Chrome.app"),
        (BrowserPolicies.Edge, "Microsoft Edge.app"),
        (BrowserPolicies.Chromium, "Chromium.app"),
        (BrowserPolicies.Brave, "Brave Browser.app"),
        (BrowserPolicies.Vivaldi, "Vivaldi.app"),
        (BrowserPolicies.Firefox, "Firefox.app"),
        (BrowserPolicies.Opera, "Opera.app")
    ];

    public Func<DateTimeOffset> Now { get; init; } = () => DateTimeOffset.UtcNow;

    public string ProfilePath => Path.Combine(stateDirectory, ProfileFileName);

    public string StatePath => Path.Combine(stateDirectory, BrowserPolicyStateFile.FileName);

    public async Task<BrowserPolicyStatus> RefreshAsync(
        UserFilterOptions users,
        IEnumerable<string?> signedInSids,
        CancellationToken cancellationToken = default)
    {
        var done = await AttemptAsync(users.LockBrowsers
            ? () => LockAsync(cancellationToken)
            : () => UnlockAsync(cancellationToken));

        var filtered = signedInSids
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(sid => !users.IsExempt(sid))
            .Order(StringComparer.Ordinal)
            .ToArray();
        var browsers = FindBrowsers();
        var profileInstalled = await IsProfileInstalledAsync(cancellationToken);
        return new BrowserPolicyStatus
        {
            Users = users.LockBrowsers && done ? filtered : [],
            Failed = users.LockBrowsers && !done ? filtered : [],
            Browsers = browsers,
            Unmanaged = browsers.Where(browser => !IsManaged(browser, profileInstalled)).ToArray()
        };
    }

    // Firefox gets back what its preferences said and the profile file goes away. An approved
    // profile stays: only the parents can remove it (WriteRemovalNoteAsync).
    public async Task<BrowserPolicyCleanup> RemoveAllAsync(CancellationToken cancellationToken = default)
    {
        var changes = ReadState().Firefox.Count;
        var failed = await RestoreFirefoxAsync(cancellationToken);
        DeleteProfile();
        return new BrowserPolicyCleanup(changes - failed.Count, failed);
    }

    // After the installation: the profile, ready for the parents to approve.
    public async Task WriteInstallNoteAsync(TextWriter output, CancellationToken cancellationToken = default)
    {
        WriteProfile();
        if (!await CheckProfileAsync(cancellationToken))
        {
            await output.WriteLineAsync(
                $"To turn off the secure DNS of Chrome, Edge, Chromium, Brave and Vivaldi too, open the profile " +
                $"as a parent with: open \"{ProfilePath}\", then approve \"{ProfileName}\" in {ApprovalPlace}.");
        }
    }

    // After the removal: what the parents still have to do.
    public async Task WriteRemovalNoteAsync(TextWriter output, CancellationToken cancellationToken = default)
    {
        if (await CheckProfileAsync(cancellationToken))
        {
            await output.WriteLineAsync(
                $"The configuration profile \"{ProfileName}\" stays: remove it in {ApprovalPlace}.");
        }
    }

    // The profile of the Chromium-based browsers, always the same for the same content: its UUIDs
    // come from its identifiers.
    public static string BuildProfile()
    {
        var text = new StringBuilder()
            .AppendLine("""<?xml version="1.0" encoding="UTF-8"?>""")
            .AppendLine("""<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">""")
            .AppendLine("""<plist version="1.0">""")
            .AppendLine("<dict>")
            .AppendLine("    <key>PayloadContent</key>")
            .AppendLine("    <array>");
        foreach (var (browser, domain, disableTor) in ChromiumPayloads)
        {
            var identifier = ProfileIdentifier + "." + domain;
            text.AppendLine("        <dict>")
                .AppendLine("            <key>DnsOverHttpsMode</key>")
                .AppendLine("            <string>off</string>")
                .AppendLine("            <key>PayloadDisplayName</key>")
                .AppendLine($"            <string>{browser}</string>")
                .AppendLine("            <key>PayloadIdentifier</key>")
                .AppendLine($"            <string>{identifier}</string>")
                .AppendLine("            <key>PayloadType</key>")
                .AppendLine($"            <string>{domain}</string>")
                .AppendLine("            <key>PayloadUUID</key>")
                .AppendLine($"            <string>{StableUuid(identifier)}</string>")
                .AppendLine("            <key>PayloadVersion</key>")
                .AppendLine("            <integer>1</integer>");
            if (disableTor)
            {
                text.AppendLine("            <key>TorDisabled</key>")
                    .AppendLine("            <true/>");
            }
            text.AppendLine("        </dict>");
        }
        return text
            .AppendLine("    </array>")
            .AppendLine("    <key>PayloadDescription</key>")
            .AppendLine("    <string>Turns off the secure DNS of Chrome, Edge, Chromium, Brave and Vivaldi, so that the filter of ParentalControl sees their requests, and the Tor windows of Brave.</string>")
            .AppendLine("    <key>PayloadDisplayName</key>")
            .AppendLine($"    <string>{ProfileName}</string>")
            .AppendLine("    <key>PayloadIdentifier</key>")
            .AppendLine($"    <string>{ProfileIdentifier}</string>")
            .AppendLine("    <key>PayloadScope</key>")
            .AppendLine("    <string>System</string>")
            .AppendLine("    <key>PayloadType</key>")
            .AppendLine("    <string>Configuration</string>")
            .AppendLine("    <key>PayloadUUID</key>")
            .AppendLine($"    <string>{StableUuid(ProfileIdentifier)}</string>")
            .AppendLine("    <key>PayloadVersion</key>")
            .AppendLine("    <integer>1</integer>")
            .AppendLine("</dict>")
            .AppendLine("</plist>")
            .ToString()
            .ReplaceLineEndings("\n");
    }

    // The values of a domain as defaults prints it: one "key = value;" line each, the key quoted
    // unless made of letters and digits, booleans as 1 and 0.
    public static Dictionary<string, string> ParseDomain(string printed)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in DomainLine().Matches(printed.ReplaceLineEndings("\n")))
        {
            values[match.Groups["key"].Value] = match.Groups["value"].Value.Trim('"');
        }
        return values;
    }

    private static bool IsManaged(string browser, bool profileInstalled)
    {
        return browser == BrowserPolicies.Firefox ||
               (profileInstalled && ChromiumPayloads.Any(payload => payload.Browser == browser));
    }

    // RFC 9562 version 8: a UUID that the application makes, here from a name.
    private static string StableUuid(string name)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(name))[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        var hex = Convert.ToHexString(bytes);
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..]}";
    }

    private async Task LockAsync(CancellationToken cancellationToken)
    {
        var current = await ReadFirefoxAsync(cancellationToken);
        var state = ReadState();
        foreach (var (key, value) in FirefoxKeys)
        {
            if (current.GetValueOrDefault(key) == (value ? "1" : "0"))
            {
                continue;
            }
            if (!state.Firefox.ContainsKey(key))
            {
                // Kept before the change, so that a failure halfway still gives it back.
                state.Firefox[key] = current.GetValueOrDefault(key);
                WriteState(state);
            }
            await RunAsync(["write", FirefoxDomain, key, "-bool", value ? "TRUE" : "FALSE"], cancellationToken);
        }
        WriteProfile();
    }

    private async Task UnlockAsync(CancellationToken cancellationToken)
    {
        var failed = await RestoreFirefoxAsync(cancellationToken);
        DeleteProfile();
        if (failed.Count > 0)
        {
            throw new InvalidOperationException($"Could not give back {string.Join(", ", failed)}.");
        }
    }

    // Each key gets back the value it had, or goes away when it had none; a key that already holds
    // it needs nothing. A key that cannot be given back stays in the state, to be tried again.
    private async Task<List<string>> RestoreFirefoxAsync(CancellationToken cancellationToken)
    {
        var state = ReadState();
        var failed = new List<string>();
        if (state.Firefox.Count == 0)
        {
            return failed;
        }

        var current = await ReadFirefoxAsync(cancellationToken);
        foreach (var (key, previous) in state.Firefox.ToArray())
        {
            if (current.GetValueOrDefault(key) != previous)
            {
                IReadOnlyList<string> arguments = previous switch
                {
                    null => ["delete", FirefoxDomain, key],
                    "1" or "0" => ["write", FirefoxDomain, key, "-bool", previous == "1" ? "TRUE" : "FALSE"],
                    _ => ["write", FirefoxDomain, key, "-string", previous]
                };
                if ((await commands.RunAsync(Defaults, arguments, cancellationToken)).ExitCode != 0)
                {
                    failed.Add($"{FirefoxDomain} {key}");
                    continue;
                }
            }
            state.Firefox.Remove(key);
            WriteState(state);
        }
        return failed;
    }

    private async Task<Dictionary<string, string>> ReadFirefoxAsync(CancellationToken cancellationToken)
    {
        var result = await commands.RunAsync(Defaults, ["read", FirefoxDomain], cancellationToken);
        if (result.ExitCode == 0)
        {
            return ParseDomain(result.StandardOutput);
        }
        // A domain that was never written does not exist yet.
        return result.StandardError.Contains("does not exist", StringComparison.Ordinal)
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : throw new InvalidOperationException(
                $"defaults read {FirefoxDomain} exited with code {result.ExitCode}: {result.StandardError.Trim()}");
    }

    private async Task<bool> IsProfileInstalledAsync(CancellationToken cancellationToken)
    {
        if (Now() - _profileCheckedAt >= ProfileCheckInterval)
        {
            _profileInstalled = await CheckProfileAsync(cancellationToken);
            _profileCheckedAt = Now();
        }
        return _profileInstalled;
    }

    private async Task<bool> CheckProfileAsync(CancellationToken cancellationToken)
    {
        var result = await commands.RunAsync(Profiles, ["show", "-type", "configuration"], cancellationToken);
        return result.ExitCode == 0 && result.StandardOutput.Contains(ProfileIdentifier, StringComparison.Ordinal);
    }

    private void WriteProfile()
    {
        var content = BuildProfile();
        if (File.Exists(ProfilePath) && File.ReadAllText(ProfilePath) == content)
        {
            return;
        }
        Directory.CreateDirectory(stateDirectory);
        File.WriteAllText(ProfilePath, content);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(ProfilePath, Readable);
        }
    }

    private void DeleteProfile()
    {
        if (File.Exists(ProfilePath))
        {
            File.Delete(ProfilePath);
        }
    }

    private string[] FindBrowsers()
    {
        return Installations
            .Where(installation => Directory.Exists(Path.Combine(applicationsDirectory, installation.Bundle)))
            .Select(installation => installation.Browser)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    // A step that fails is tried again at the next check; the problem is logged once.
    private async Task<bool> AttemptAsync(Func<Task> step)
    {
        try
        {
            await step();
            _failing = false;
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            if (!_failing)
            {
                _failing = true;
                logger.LogWarning(ex, "Could not change the browser policies.");
            }
            return false;
        }
    }

    private async Task RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var result = await commands.RunAsync(Defaults, arguments, cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"defaults {string.Join(' ', arguments)} exited with code {result.ExitCode}: {result.StandardError.Trim()}");
        }
    }

    private MacBrowserPolicyState ReadState()
    {
        try
        {
            return File.Exists(StatePath)
                ? JsonSerializer.Deserialize<MacBrowserPolicyState>(File.ReadAllText(StatePath)) ?? new MacBrowserPolicyState()
                : new MacBrowserPolicyState();
        }
        catch (JsonException ex)
        {
            throw new IOException($"{StatePath} cannot be read.", ex);
        }
    }

    private void WriteState(MacBrowserPolicyState state)
    {
        if (state.Firefox.Count == 0)
        {
            if (File.Exists(StatePath))
            {
                File.Delete(StatePath);
            }
            return;
        }
        Directory.CreateDirectory(stateDirectory);
        File.WriteAllText(StatePath, JsonSerializer.Serialize(state, Indented));
    }

    [GeneratedRegex("""^\s*"?(?<key>[^"=\s]+)"?\s*=\s*(?<value>.*?);\s*$""", RegexOptions.Multiline)]
    private static partial Regex DomainLine();
}

// The values that the keys of Firefox had before the protection set its own: null for a key that
// did not exist.
public sealed class MacBrowserPolicyState
{
    public Dictionary<string, string?> Firefox { get; set; } = new(StringComparer.Ordinal);
}
