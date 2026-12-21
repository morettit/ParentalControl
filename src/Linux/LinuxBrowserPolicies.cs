using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Platform;
using ParentalControl.Windows;

namespace ParentalControl.Linux;

// The secure DNS of the browsers, turned off (M12). On Linux the browsers read their mandatory
// policies only from folders of the system, so the lock applies to every account, parents
// included: it only takes away the encrypted DNS, and for the exempt accounts the normal DNS is
// not filtered anyway. The files are root's (0644 in folders 0755), so no user can change them.
// root is "/" on a computer; the tests give a folder of their own.
public sealed class LinuxBrowserPolicies(string root, string stateFile, ILogger<LinuxBrowserPolicies> logger)
    : IBrowserPolicyEnforcer
{
    public const string FileName = "parentalcontrol.json";
    public const string FirefoxPolicies = "/etc/firefox/policies/policies.json";

    private const UnixFileMode Readable =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    private const UnixFileMode Folder =
        Readable | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    // Chromium-based browsers read every JSON file of their managed folder: the protection adds a
    // file of its own and deletes it when the lock is turned off. Written also for the browsers
    // that are not installed yet.
    public static IReadOnlyList<ManagedPolicyFile> ManagedFiles { get; } =
    [
        new(BrowserPolicies.Chrome, "/etc/opt/chrome/policies/managed", """{ "DnsOverHttpsMode": "off" }"""),
        new(BrowserPolicies.Chromium, "/etc/chromium/policies/managed", """{ "DnsOverHttpsMode": "off" }"""),
        // The Chromium of Ubuntu, a snap, reads this folder.
        new(BrowserPolicies.Chromium, "/etc/chromium-browser/policies/managed", """{ "DnsOverHttpsMode": "off" }"""),
        new(BrowserPolicies.Edge, "/etc/opt/edge/policies/managed", """{ "DnsOverHttpsMode": "off" }"""),
        new(BrowserPolicies.Brave, "/etc/brave/policies/managed", """{ "DnsOverHttpsMode": "off", "TorDisabled": true }"""),
        // Verified in phase 0: Vivaldi reads neither /etc/opt/vivaldi nor /etc/chromium.
        new(BrowserPolicies.Vivaldi, "/etc/vivaldi/policies/managed", """{ "DnsOverHttpsMode": "off" }""")
    ];

    // Where each browser is found installed, for status.json. The Chromium browsers of Flatpak and
    // Opera do not read the policies of the system.
    public static IReadOnlyList<(string Browser, string Path)> Installations { get; } =
    [
        (BrowserPolicies.Chrome, "/opt/google/chrome"),
        (BrowserPolicies.Chromium, "/usr/bin/chromium"),
        (BrowserPolicies.Chromium, "/usr/bin/chromium-browser"),
        (BrowserPolicies.Chromium, "/snap/bin/chromium"),
        (BrowserPolicies.Edge, "/opt/microsoft/msedge"),
        (BrowserPolicies.Brave, "/opt/brave.com/brave"),
        (BrowserPolicies.Vivaldi, "/opt/vivaldi"),
        (BrowserPolicies.Firefox, "/usr/lib/firefox"),
        (BrowserPolicies.Firefox, "/usr/lib64/firefox"),
        (BrowserPolicies.Firefox, "/snap/bin/firefox"),
        (BrowserPolicies.Firefox, FirefoxFlatpak),
        (BrowserPolicies.Opera, "/usr/lib/x86_64-linux-gnu/opera"),
        (BrowserPolicies.Opera, "/snap/bin/opera"),
        ("Chromium (Flatpak)", "/var/lib/flatpak/app/org.chromium.Chromium"),
        ("Brave (Flatpak)", "/var/lib/flatpak/app/com.brave.Browser"),
        ("Chrome (Flatpak)", "/var/lib/flatpak/app/com.google.Chrome")
    ];

    private const string FirefoxFlatpak = "/var/lib/flatpak/app/org.mozilla.firefox";

    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);

    // The Flatpak of Firefox reads only the policies of its system extension.
    public static string FirefoxFlatpakPolicies(Architecture architecture)
    {
        var name = architecture == Architecture.Arm64 ? "aarch64" : "x86_64";
        return $"/var/lib/flatpak/extension/org.mozilla.firefox.systemconfig/{name}/stable/policies/policies.json";
    }

    public BrowserPolicyStatus Refresh(UserFilterOptions users, IEnumerable<string?> signedInSids)
    {
        var state = ReadState();
        var failed = users.LockBrowsers ? Lock(state) : Unlock(state);
        WriteState(state);

        var filtered = signedInSids
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(sid => !users.IsExempt(sid))
            .Order(StringComparer.Ordinal)
            .ToArray();
        var browsers = FindBrowsers();
        return new BrowserPolicyStatus
        {
            Users = users.LockBrowsers && failed.Count == 0 ? filtered : [],
            Failed = users.LockBrowsers && failed.Count > 0 ? filtered : [],
            Browsers = browsers,
            Unmanaged = browsers.Where(browser => !BrowserPolicies.IsManaged(browser)).ToArray()
        };
    }

    // Undoes every change: the files of the protection go away and Firefox gets back what its
    // policies said before. Cleaned counts the files restored; Failed names those that were not.
    public BrowserPolicyCleanup RemoveAll()
    {
        var state = ReadState();
        var changes = state.ManagedFiles.Count + state.Firefox.Count;
        var failed = Unlock(state);
        WriteState(state);
        return new BrowserPolicyCleanup(changes - state.ManagedFiles.Count - state.Firefox.Count, failed);
    }

    // The files of the policies change at once.
    Task<BrowserPolicyStatus> IBrowserPolicyEnforcer.RefreshAsync(
        UserFilterOptions users,
        IEnumerable<string?> signedInSids,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(Refresh(users, signedInSids));
    }

    Task<BrowserPolicyCleanup> IBrowserPolicyEnforcer.RemoveAllAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(RemoveAll());
    }

    private List<string> Lock(LinuxBrowserPolicyState state)
    {
        var failed = new List<string>();
        foreach (var managed in ManagedFiles)
        {
            var path = managed.Directory + "/" + FileName;
            Attempt(path, failed, () =>
            {
                var file = OnDisk(path);
                if (File.Exists(file) && File.ReadAllText(file) == managed.Content)
                {
                    return;
                }
                CreateFolders(state, managed.Directory);
                File.WriteAllText(file, managed.Content);
                SetMode(file, Readable);
                if (!state.ManagedFiles.Contains(path))
                {
                    state.ManagedFiles.Add(path);
                }
            });
        }

        foreach (var path in FirefoxTargets())
        {
            Attempt(path, failed, () => LockFirefox(state, path));
        }
        return failed;
    }

    private List<string> Unlock(LinuxBrowserPolicyState state)
    {
        var failed = new List<string>();
        foreach (var path in state.ManagedFiles.ToArray())
        {
            Attempt(path, failed, () =>
            {
                var file = OnDisk(path);
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
                state.ManagedFiles.Remove(path);
            });
        }
        foreach (var entry in state.Firefox.ToArray())
        {
            Attempt(entry.Path, failed, () =>
            {
                RestoreFirefox(entry);
                state.Firefox.Remove(entry);
            });
        }
        // The folders the protection created, the deepest first, once they are empty.
        foreach (var folder in state.CreatedFolders.OrderByDescending(path => path.Length).ToArray())
        {
            var directory = OnDisk(folder);
            if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
            {
                continue;
            }
            Attempt(folder, failed, () =>
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory);
                }
                state.CreatedFolders.Remove(folder);
            });
        }
        return failed;
    }

    // Firefox reads one policies.json, which may hold the policies of the administrator too: only
    // DNSOverHTTPS changes, and the value it had is kept to be put back.
    private void LockFirefox(LinuxBrowserPolicyState state, string path)
    {
        var file = OnDisk(path);
        var existed = File.Exists(file);
        var document = existed ? ParsePolicies(file) : new JsonObject();
        var policies = document["policies"] as JsonObject;
        if (policies is null)
        {
            policies = new JsonObject();
            document["policies"] = policies;
        }

        var wanted = new JsonObject { ["Enabled"] = false, ["Locked"] = true };
        var current = policies["DNSOverHTTPS"];
        if (current is not null && JsonNode.DeepEquals(current, wanted))
        {
            return;
        }
        if (state.Firefox.All(entry => entry.Path != path))
        {
            state.Firefox.Add(new FirefoxPolicyChange { Path = path, Existed = existed, Previous = current?.ToJsonString() });
        }
        policies["DNSOverHTTPS"] = wanted;
        CreateFolders(state, path[..path.LastIndexOf('/')]);
        File.WriteAllText(file, document.ToJsonString(Indented) + "\n");
        SetMode(file, Readable);
    }

    private void RestoreFirefox(FirefoxPolicyChange entry)
    {
        var file = OnDisk(entry.Path);
        if (!File.Exists(file))
        {
            return;
        }

        var document = ParsePolicies(file);
        var policies = document["policies"] as JsonObject;
        if (policies is null)
        {
            return;
        }
        if (entry.Previous is null)
        {
            policies.Remove("DNSOverHTTPS");
        }
        else
        {
            policies["DNSOverHTTPS"] = JsonNode.Parse(entry.Previous);
        }

        // A file that the protection created and that holds nothing else goes away.
        if (!entry.Existed && policies.Count == 0 && document.Count == 1)
        {
            File.Delete(file);
            return;
        }
        File.WriteAllText(file, document.ToJsonString(Indented) + "\n");
    }

    // A file that is not valid JSON belongs to someone else: it is never overwritten.
    private static JsonObject ParsePolicies(string file)
    {
        return JsonNode.Parse(
                   File.ReadAllText(file),
                   documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip })
               as JsonObject
               ?? throw new InvalidDataException($"{file} does not hold a JSON object.");
    }

    private IEnumerable<string> FirefoxTargets()
    {
        yield return FirefoxPolicies;
        if (Directory.Exists(OnDisk(FirefoxFlatpak)))
        {
            yield return FirefoxFlatpakPolicies(RuntimeInformation.OSArchitecture);
        }
    }

    private string[] FindBrowsers()
    {
        return Installations
            .Where(installation => Path.Exists(OnDisk(installation.Path)))
            .Select(installation => installation.Browser)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private void CreateFolders(LinuxBrowserPolicyState state, string folder)
    {
        var missing = new List<string>();
        for (var current = folder; current.Length > 1; current = current[..current.LastIndexOf('/')])
        {
            if (Directory.Exists(OnDisk(current)))
            {
                break;
            }
            missing.Add(current);
        }
        foreach (var path in Enumerable.Reverse(missing))
        {
            Directory.CreateDirectory(OnDisk(path));
            SetMode(OnDisk(path), Folder);
            state.CreatedFolders.Add(path);
        }
    }

    // A step that fails is tried again at the next check; each problem is logged once.
    private void Attempt(string path, List<string> failed, Action action)
    {
        try
        {
            action();
            _reported.Remove(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            failed.Add(path);
            if (_reported.Add(path))
            {
                logger.LogWarning(ex, "Could not change the browser policies in {Path}.", path);
            }
        }
    }

    private LinuxBrowserPolicyState ReadState()
    {
        try
        {
            return File.Exists(stateFile)
                ? JsonSerializer.Deserialize<LinuxBrowserPolicyState>(File.ReadAllText(stateFile)) ?? new LinuxBrowserPolicyState()
                : new LinuxBrowserPolicyState();
        }
        catch (JsonException ex)
        {
            throw new IOException($"{stateFile} cannot be read.", ex);
        }
    }

    private void WriteState(LinuxBrowserPolicyState state)
    {
        if (state.IsEmpty)
        {
            if (File.Exists(stateFile))
            {
                File.Delete(stateFile);
            }
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(stateFile)!);
        File.WriteAllText(stateFile, JsonSerializer.Serialize(state, Indented));
    }

    private string OnDisk(string path)
    {
        return Path.Combine(root, path.TrimStart('/'));
    }

    private static void SetMode(string path, UnixFileMode mode)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, mode);
        }
    }
}

// The managed folder of a Chromium-based browser and the content of the file of the protection.
public sealed record ManagedPolicyFile(string Browser, string Directory, string Content);

// What the protection changed, so that it can undo exactly that.
public sealed class LinuxBrowserPolicyState
{
    public List<string> ManagedFiles { get; set; } = [];

    public List<FirefoxPolicyChange> Firefox { get; set; } = [];

    // The folders created for the files, removed again once empty.
    public List<string> CreatedFolders { get; set; } = [];

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsEmpty => ManagedFiles.Count == 0 && Firefox.Count == 0 && CreatedFolders.Count == 0;
}

// The DNSOverHTTPS policy that a policies.json of Firefox held before the protection set its own:
// null when it had none. Existed is false for a file that the protection created.
public sealed class FirefoxPolicyChange
{
    public string Path { get; set; } = "";

    public bool Existed { get; set; }

    public string? Previous { get; set; }
}
