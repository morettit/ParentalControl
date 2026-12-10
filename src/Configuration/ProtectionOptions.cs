namespace ParentalControl.Configuration;

public sealed class ProtectionOptions
{
    public const string SectionName = "ParentalControl";

    // Category recorded for the domains listed in BlockedDomains.
    public const string ManualCategory = "configured";

    public string[] BlockedDomains { get; set; } = [];
    public Dictionary<string, CategoryListOptions> CategoryLists { get; set; } = new();
    public int RefreshIntervalMinutes { get; set; } = 60;
    public bool UpdateHostsFile { get; set; } = true;
    public TrackingOptions Tracking { get; set; } = new();
    public UiOptions Ui { get; set; } = new();

    // True when something is configured to be blocked: a manual domain or an enabled
    // category with at least one source.
    public bool HasBlockSources()
    {
        return BlockedDomains.Any(domain => !string.IsNullOrWhiteSpace(domain)) ||
               CategoryLists.Values.Any(category =>
                   category.Enabled &&
                   category.Urls.Any(url => !string.IsNullOrWhiteSpace(url)));
    }
}

public sealed class CategoryListOptions
{
    public bool Enabled { get; set; }
    public string[] Urls { get; set; } = [];
}

public sealed class TrackingOptions
{
    public bool Enabled { get; set; } = true;
    public string DatabasePath { get; set; } =
        @"C:\ProgramData\ParentalControl\data\tracking.db";
    public string BackupDirectory { get; set; } =
        @"C:\ProgramData\ParentalControl\backups";
    public int BackupCount { get; set; } = 7;
    public int FlushIntervalSeconds { get; set; } = 30;
    public int RetentionMaintenanceIntervalHours { get; set; } = 24;
    public int DnsPort { get; set; } = 53;
    public string UpstreamDns { get; set; } = "1.1.1.1"; // NOSONAR: public DNS resolver default
}

public sealed class UiOptions
{
    public string Language { get; set; } = "it-IT";
}
