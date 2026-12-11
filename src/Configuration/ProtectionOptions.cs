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
    public UserFilterOptions Users { get; set; } = new();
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

// Who the blocks apply to. Without exempt users every account is filtered.
public sealed class UserFilterOptions
{
    public UserFilterMode Mode { get; set; } = UserFilterMode.ActiveSession;

    // Accounts that are never filtered, for example the parents, identified by their SID.
    public ExemptUserOptions[] Exempt { get; set; } = [];

    // Categories also blocked for exempt users; ManualCategory stands for the sites added by hand.
    public string[] Everyone { get; set; } = [];

    // For the filtered accounts the protection sets the browser policies that turn off secure
    // DNS (DNS over HTTPS) and the Tor windows of Brave, which would bypass the DNS filter.
    public bool LockBrowsers { get; set; } = true;

    public bool HasExemptions => Exempt.Any(user => !string.IsNullOrWhiteSpace(user.Sid));

    public bool IsExempt(string? sid)
    {
        return !string.IsNullOrWhiteSpace(sid) &&
               Exempt.Any(user => string.Equals(user.Sid, sid, StringComparison.OrdinalIgnoreCase));
    }

    public bool AppliesToEveryone(string category)
    {
        return Everyone.Any(entry => string.Equals(entry?.Trim(), category, StringComparison.OrdinalIgnoreCase));
    }
}

public enum UserFilterMode
{
    // Only the user at the computer counts: exempt users browse freely while they use it.
    ActiveSession,

    // Every signed-in user counts: the blocks stay while a filtered user is signed in.
    AnySession
}

public sealed class ExemptUserOptions
{
    public string Sid { get; set; } = "";
    public string Name { get; set; } = "";
}
