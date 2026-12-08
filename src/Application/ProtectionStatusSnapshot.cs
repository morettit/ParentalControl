namespace ParentalControl.Application;

public sealed record ProtectionStatusSnapshot(
    bool TrackingEnabled,
    string DatabasePath,
    bool DatabaseExists,
    bool UpdateHostsFile,
    int RefreshIntervalMinutes);
