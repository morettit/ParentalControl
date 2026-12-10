using System.IO;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Tracking;
using ParentalControl.UI.WPF.Localization;

namespace ParentalControl.UI.WPF;

// Sample state used to capture the documentation screenshots: nothing is read from or
// written to the computer while it is active.
public sealed partial class MainViewModel
{
    private static readonly (int Minutes, string Domain, string Category)[] SampleBlocks =
    [
        (3, "casino-royale.example", "gambling"),
        (11, "adult-videos.example", "adult"),
        (26, "free-prizes.example", "malware"),
        (58, "breaking-hoax.example", "fakenews"),
        (95, "poker-online.example", "gambling"),
        (140, "games-online.example", "configured"),
        (215, "lucky-spin.example", "gambling"),
        (380, "adult-chat.example", "adult"),
        (620, "secure-login.example", "malware"),
        (1500, "miracle-news.example", "fakenews")
    ];

    public bool IsCaptureMode => _isCaptureMode;

    public void EnterCaptureMode(int pageIndex, bool expandAdvanced, bool withPendingChange = false)
    {
        _isCaptureMode = true;
        var now = _services.UtcNow();

        foreach (var category in Categories.Where(category => category.IsRecommended && category.Urls.Count > 0))
        {
            category.Enabled = true;
        }
        if (BlockedSites.Count == 0)
        {
            BlockedSites.Add(new BlockedSiteViewModel("games-online.example"));
            BlockedSites.Add(new BlockedSiteViewModel("short-videos.example"));
        }
        ShowSampleUsers();
        _savedSnapshot = CaptureSnapshot();
        UpdatePendingChanges();
        _canEditSettings = true;
        OnEditabilityChanged();
        // The screenshots show the paths of an installed protection, not those of the
        // computer that captures them.
        _settingsPath = Path.Combine(InstallationPaths.ProtectedDirectory, InstallationPaths.SettingsFileName);
        _databaseInfoText = Format(
            "DatabaseInfo",
            new TrackingOptions().DatabasePath,
            FormatSize(2_400_000),
            DisplayTime.Short(now.AddMinutes(-3)));

        // The children's blocks alternate, as on a computer they share.
        var children = SampleUsers.Where(user => !user.Exempt).ToArray();
        var records = SampleBlocks
            .Select((sample, index) => new TrackingRecord(
                now.AddMinutes(-sample.Minutes),
                sample.Domain,
                sample.Category,
                "hosts-blocklist",
                true,
                children[index % children.Length].Sid,
                children[index % children.Length].Name))
            .ToArray();
        _installation = ProtectionInstallation.Service;
        _lastCheckedAt = now;
        ProtectionState = ProtectionState.Protected;
        _blockedToday = 12;
        _blockedThisWeek = 87;
        _topCategory = new HistoryAggregate("gambling", 31);
        _recentRecords = records.Take(RecentBlockCount).ToArray();
        RebuildRecentBlocks();
        OnOverviewChanged();

        MergeCategoryOptions(records.Select(record => record.Category));
        MergeUserOptions(children.Select(user => new HistoryUser(user.Sid, user.Name)));
        _historyLoaded = true;
        _historyTotal = 87;
        _historyRecords = records;
        RebuildHistoryItems();
        SelectedHistoryItem = History.FirstOrDefault();
        OnHistoryPageChanged();

        IsAdvancedExpanded = expandAdvanced;
        SelectedPageIndex = pageIndex;
        // Shows the unsaved-changes bar, which explains the explicit save.
        if (withPendingChange && Categories.FirstOrDefault(category => category.Name == "social") is { } social)
        {
            social.Enabled = true;
        }
        ShowStatus(UiStrings.Get("Ready"));
        OnPropertyChanged(string.Empty);
    }
}
