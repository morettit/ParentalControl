namespace ParentalControl.Configuration;

public sealed class ProtectionOptions
{
    public const string SectionName = "ParentalControl";

    public string[] BlockedDomains { get; set; } = [];
    public Dictionary<string, CategoryListOptions> CategoryLists { get; set; } = new();
    public int RefreshIntervalMinutes { get; set; } = 60;
    public bool UpdateHostsFile { get; set; } = true;
    public bool UpdateFirewallRules { get; set; } = false;
    public TrackingOptions Tracking { get; set; } = new();
    public UiOptions Ui { get; set; } = new();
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
    public int SchemaVersion { get; set; } = 2;
    public int FlushIntervalSeconds { get; set; } = 30;
    public int RetentionMaintenanceIntervalHours { get; set; } = 24;
    public int DnsPort { get; set; } = 53;
    public string UpstreamDns { get; set; } = "1.1.1.1"; // NOSONAR: public DNS resolver default
}

public sealed class UiOptions
{
    public string Language { get; set; } = "it-IT";
}
