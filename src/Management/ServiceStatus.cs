using System.Text.Json;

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

public sealed class ServiceStatusFile(string path)
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public string Path { get; } = System.IO.Path.GetFullPath(path);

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

    // Replaced atomically, so a reader never sees a half-written file.
    public void Write(ServiceStatus status)
    {
        var temporaryPath = Path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(status, Indented));
        File.Move(temporaryPath, Path, overwrite: true);
    }
}
