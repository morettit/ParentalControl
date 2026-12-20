using System.Text.Json;
using System.Text.Json.Serialization;

namespace ParentalControl.Management;

// Progress of the running protection: written by the service, read by the user interface.
public sealed record ServiceStatus
{
    // When the service last read a changed settings file.
    public DateTimeOffset? SettingsLoadedAt { get; init; }

    // When the service finished applying the settings read at SettingsLoadedAt.
    public DateTimeOffset? SettingsAppliedAt { get; init; }

    public DateTimeOffset? ListsUpdatedAt { get; init; }

    public int BlockedDomains { get; init; }

    // Where the browser policies of the filtered accounts are in force; null until checked.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BrowserPolicyStatus? BrowserPolicies { get; init; }

    // Settings saved at savedAt are in effect once the service has read them and finished
    // applying them afterwards; a periodic refresh alone does not count.
    public bool HasApplied(DateTimeOffset savedAt)
    {
        return HasLoaded(savedAt) && SettingsAppliedAt >= SettingsLoadedAt;
    }

    public bool HasLoaded(DateTimeOffset savedAt)
    {
        return SettingsLoadedAt >= savedAt;
    }
}

public sealed record BrowserPolicyStatus
{
    // Accounts, by SID, whose browsers have the policies set by the protection.
    public IReadOnlyList<string> Users { get; init; } = [];

    // Filtered accounts whose policies could not be set or read back at the last check.
    public IReadOnlyList<string> Failed { get; init; } = [];

    // Browsers installed on the computer or in the profiles of the filtered accounts.
    public IReadOnlyList<string> Browsers { get; init; } = [];

    // The installed browsers that do not accept policies, whose secure DNS stays available.
    public IReadOnlyList<string> Unmanaged { get; init; } = [];

    public bool HasSameContent(BrowserPolicyStatus other)
    {
        return Users.SequenceEqual(other.Users, StringComparer.OrdinalIgnoreCase) &&
               Failed.SequenceEqual(other.Failed, StringComparer.OrdinalIgnoreCase) &&
               Browsers.SequenceEqual(other.Browsers, StringComparer.OrdinalIgnoreCase) &&
               Unmanaged.SequenceEqual(other.Unmanaged, StringComparer.OrdinalIgnoreCase);
    }
}

public sealed class ServiceStatusFile(string path)
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    private readonly Lock _gate = new();
    private ServiceStatus _current = new();

    public string Path { get; } = System.IO.Path.GetFullPath(path);

    // The status of this process, as last written or attempted.
    public ServiceStatus Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    // A missing, partially replaced or unreadable file simply means "no status yet".
    public ServiceStatus? Read()
    {
        try
        {
            return File.Exists(Path)
                ? JsonSerializer.Deserialize<ServiceStatus>(File.ReadAllText(Path))
                : null;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    // Changes part of the status and writes the whole of it: the protection and the browser
    // policies report through the same file, each without overwriting what the other wrote.
    // The change is kept even when the file cannot be written.
    public ServiceStatus Update(Func<ServiceStatus, ServiceStatus> change)
    {
        lock (_gate)
        {
            _current = change(_current);
            Write(_current);
            return _current;
        }
    }

    // Replaced atomically, so a reader never sees a half-written file. On Linux and macOS it is
    // readable by every user, whatever the umask of the service.
    public void Write(ServiceStatus status)
    {
        var temporaryPath = Path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(status, Indented));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                temporaryPath,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }
        File.Move(temporaryPath, Path, overwrite: true);
    }
}
