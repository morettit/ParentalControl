using System.Collections.ObjectModel;
using System.Net;
using ParentalControl.Management;
using ParentalControl.Tracking;
using ParentalControl.UI.Localization;

namespace ParentalControl.UI;

public enum ProtectionState
{
    Checking,
    NotInstalled,
    ServiceUnreachable,
    NothingSelected,
    Protected
}

// What the protection is doing on this computer, and the summary of the overview page.
public sealed partial class MainViewModel
{
    private const int RecentBlockCount = 5;
    private ProtectionState _protectionState = ProtectionState.Checking;
    private ProtectionInstallation? _installation;
    private bool _isChangingProtection;
    private string _changingProtectionText = "";
    private DateTimeOffset? _lastCheckedAt;
    private int _blockedToday;
    private int _blockedThisWeek;
    private HistoryAggregate? _topCategory;
    private IReadOnlyCollection<TrackingRecord> _recentRecords = [];

    public ObservableCollection<RecentBlockItem> RecentBlocks { get; } = [];

    public RelayCommand RefreshStatusCommand { get; }
    public RelayCommand ActivateProtectionCommand { get; }
    public RelayCommand DeactivateProtectionCommand { get; }
    public RelayCommand ChooseCategoriesCommand { get; }
    public RelayCommand BlockSiteCommand { get; }
    public RelayCommand OpenHistoryCommand { get; }

    public ProtectionState ProtectionState
    {
        get => _protectionState;
        private set
        {
            _protectionState = value;
            OnPropertyChanged();
            OnStatePanelChanged();
        }
    }

    // While the CLI turns the protection on or off, the state panel says so, as the authentication
    // window of the system may open over the interface; its actions wait for the end.
    public bool IsChangingProtection => _isChangingProtection;

    public string StateTitle => _isChangingProtection
        ? _changingProtectionText
        : UiStrings.Get($"State{_protectionState}Title");

    public string StateDescription
    {
        get
        {
            if (_isChangingProtection)
            {
                return UiStrings.Get("ChangingProtectionHint");
            }
            return _protectionState == ProtectionState.Protected
                ? DescribeActiveBlocks()
                : UiStrings.Get($"State{_protectionState}Description");
        }
    }

    public StatusKind StateKind => _isChangingProtection
        ? StatusKind.Info
        : _protectionState switch
        {
            ProtectionState.Protected => StatusKind.Success,
            ProtectionState.ServiceUnreachable => StatusKind.Error,
            ProtectionState.NotInstalled or ProtectionState.NothingSelected => StatusKind.Warning,
            _ => StatusKind.Info
        };

    // Segoe MDL2 Assets: shield, warning, info and sync.
    public string StateGlyph => _isChangingProtection
        ? "\uE895"
        : _protectionState switch
        {
            ProtectionState.Protected or ProtectionState.NotInstalled => "\uEA18",
            ProtectionState.ServiceUnreachable => "\uE7BA",
            ProtectionState.NothingSelected => "\uE946",
            _ => "\uE895"
        };

    public bool ShowActivate => !_isChangingProtection && _protectionState == ProtectionState.NotInstalled;

    public bool ShowChooseCategories => !_isChangingProtection && _protectionState == ProtectionState.NothingSelected;

    public bool ShowCheckAgain => !_isChangingProtection && _protectionState == ProtectionState.ServiceUnreachable;

    public bool ShowRefresh => !_isChangingProtection && _protectionState != ProtectionState.ServiceUnreachable;

    public bool ShowDeactivate => !_isChangingProtection && _protectionState is ProtectionState.ServiceUnreachable
        or ProtectionState.NothingSelected
        or ProtectionState.Protected;

    public string InstallationText => _installation switch
    {
        ProtectionInstallation.Service => UiStrings.Get("InstallationService"),
        ProtectionInstallation.Task => UiStrings.Get("InstallationTask"),
        ProtectionInstallation.None => UiStrings.Get("InstallationNone"),
        _ => UiStrings.Get("ToVerify")
    };

    // What the installation means for the family, "Starts with the computer by itself · checked at
    // 10:32": its technical name is among the advanced settings. Nothing before the first check.
    public string StateDetailsText
    {
        get
        {
            if (_isChangingProtection || _lastCheckedAt is not { } checkedAt)
            {
                return "";
            }
            var installed = _installation is ProtectionInstallation.Service or ProtectionInstallation.Task;
            return Format(installed ? "StateDetailsInstalled" : "StateDetailsChecked", DisplayTime.TimeOfDay(checkedAt));
        }
    }

    public bool HasStateDetails => StateDetailsText.Length > 0;

    public int BlockedToday => _blockedToday;

    public int BlockedThisWeek => _blockedThisWeek;

    public string TopCategoryText => _topCategory is null
        ? UiStrings.Get("OverviewNoTopCategory")
        : CategoryCatalog.GetDisplayName(_topCategory.Name);

    public string TopCategoryCountText => _topCategory is null
        ? ""
        : FormatBlockCount(_topCategory.Count);

    public bool HasRecentBlocks => RecentBlocks.Count > 0;

    private async Task RefreshStatusAsync()
    {
        await RefreshStatusCoreAsync();
        UseSelectedLanguage();
        ShowStatus(UiStrings.Get("StatusUpdated"));
    }

    private async Task RefreshStatusCoreAsync()
    {
        var installation = await _taskScheduler.GetInstallationAsync(CancellationToken.None);
        var state = await EvaluateProtectionStateAsync(installation);
        UseSelectedLanguage();
        _installation = installation;
        ProtectionState = state;
        _lastCheckedAt = _services.UtcNow();
        OnPropertyChanged(nameof(InstallationText));
        OnPropertyChanged(nameof(StateDetailsText));
        OnPropertyChanged(nameof(HasStateDetails));
        RefreshBrowserPolicyStatus();
        await RefreshOverviewAsync();
    }

    // Installed is not enough: the local DNS filter must answer, and something must be
    // selected for blocking, before the computer is reported as protected.
    private async Task<ProtectionState> EvaluateProtectionStateAsync(ProtectionInstallation installation)
    {
        if (installation == ProtectionInstallation.None)
        {
            return ProtectionState.NotInstalled;
        }
        var endpoint = new IPEndPoint(IPAddress.Loopback, _options.Tracking.DnsPort);
        if (!await _services.DnsProbe.IsRespondingAsync(endpoint, CancellationToken.None))
        {
            return ProtectionState.ServiceUnreachable;
        }
        return _options.HasBlockSources()
            ? ProtectionState.Protected
            : ProtectionState.NothingSelected;
    }

    // After a save the probe result is still valid: only what is selected may have changed.
    private void UpdateProtectionStateFromOptions()
    {
        if (_protectionState is ProtectionState.NothingSelected or ProtectionState.Protected)
        {
            ProtectionState = _options.HasBlockSources()
                ? ProtectionState.Protected
                : ProtectionState.NothingSelected;
        }
    }

    private async Task RefreshOverviewAsync()
    {
        var now = _services.UtcNow();
        var today = now.ToLocalTime().Date;
        var midnight = new DateTimeOffset(today, TimeZoneInfo.Local.GetUtcOffset(today));
        var week = await _history.QueryAsync(
            new HistoryFilter(now.AddDays(-7), now, Blocked: true),
            RecentBlockCount,
            0,
            CancellationToken.None);
        var sinceMidnight = await _history.QueryAsync(
            new HistoryFilter(midnight.ToUniversalTime(), now, Blocked: true),
            1,
            0,
            CancellationToken.None);
        UseSelectedLanguage();

        _blockedThisWeek = week.Summary.Total;
        _blockedToday = sinceMidnight.Summary.Total;
        _topCategory = week.TopCategories.FirstOrDefault();
        _recentRecords = week.Records;
        RebuildRecentBlocks();
        OnOverviewChanged();
    }

    private void OnOverviewChanged()
    {
        OnPropertyChanged(nameof(BlockedToday));
        OnPropertyChanged(nameof(BlockedThisWeek));
        OnPropertyChanged(nameof(TopCategoryText));
        OnPropertyChanged(nameof(TopCategoryCountText));
    }

    private void RebuildRecentBlocks()
    {
        var now = _services.UtcNow();
        RecentBlocks.Clear();
        foreach (var record in _recentRecords)
        {
            RecentBlocks.Add(new RecentBlockItem(
                DisplayTime.Relative(record.Timestamp, now),
                record.Domain,
                CategoryCatalog.GetDisplayName(record.Category)));
        }
        OnPropertyChanged(nameof(HasRecentBlocks));
    }

    // Describes the saved selection, which is what the protection is enforcing.
    private string DescribeActiveBlocks()
    {
        var categories = _savedSnapshot.Categories.Count(category =>
            category.Enabled && category.Urls.Length > 0);
        var sites = _savedSnapshot.BlockedDomains.Count;
        var parts = new List<string>
        {
            categories == 1
                ? UiStrings.Get("ActiveCategoriesOne")
                : Format("ActiveCategoriesMany", categories)
        };
        if (sites > 0)
        {
            parts.Add(sites == 1 ? UiStrings.Get("ManualSitesOne") : Format("ManualSitesMany", sites));
        }
        return string.Join(" · ", parts);
    }

    private static string FormatBlockCount(int count)
    {
        return count == 1 ? UiStrings.Get("BlocksOne") : Format("BlocksMany", count);
    }

    private async Task ActivateProtectionAsync()
    {
        if (!await ConfirmPendingChangesAsync())
        {
            return;
        }

        await ChangeProtectionAsync(_taskScheduler.InstallAsync, "Activating", "ActivationOk", "ActivationFailed");
    }

    private async Task DeactivateProtectionAsync()
    {
        if (!await _dialogs.ConfirmAsync(
                UiStrings.Get("DeactivateTitle"),
                UiStrings.Get("DeactivateMessage"),
                UiStrings.Get("DeactivateConfirm")) ||
            !await ConfirmPendingChangesAsync())
        {
            return;
        }

        await ChangeProtectionAsync(_taskScheduler.RemoveAsync, "Deactivating", "DeactivationOk", "DeactivationFailed");
    }

    // The CLI may have done part of the work before failing, so the state is read again either
    // way; a cancelled authentication changed nothing and reaches the message bar as such.
    private async Task ChangeProtectionAsync(
        Func<CancellationToken, Task> change,
        string progressKey,
        string successKey,
        string failureKey)
    {
        CancelApplyConfirmation();
        _changingProtectionText = UiStrings.Get(progressKey);
        ShowStatus(_changingProtectionText);
        SetChangingProtection(true);
        try
        {
            // Not cancelled: cancelling would end only the wait, while the elevated CLI kept running.
            var failure = await TryChangeAsync(change);
            UseSelectedLanguage();
            // Once installed, the protection reads its own copy of the settings.
            ReloadSettings();
            await RefreshStatusCoreAsync();
            UseSelectedLanguage();
            if (failure is null)
            {
                ShowStatus(UiStrings.Get(successKey), StatusKind.Success);
            }
            else
            {
                ShowStatus(UiStrings.Get(failureKey), StatusKind.Error, DescribeFailure(failure));
            }
        }
        catch (FileNotFoundException)
        {
            UseSelectedLanguage();
            ShowStatus(UiStrings.Get("CliNotFound"), StatusKind.Error);
        }
        finally
        {
            SetChangingProtection(false);
        }
    }

    private static async Task<CliCommandException?> TryChangeAsync(Func<CancellationToken, Task> change)
    {
        try
        {
            await change(CancellationToken.None);
            return null;
        }
        catch (CliCommandException failure)
        {
            return failure;
        }
    }

    // The CLI runs for several seconds and may move the settings to the protected folder: until
    // it ends nothing can be edited or saved, so no change is lost or written to the old file.
    private void SetChangingProtection(bool value)
    {
        _isChangingProtection = value;
        OnEditabilityChanged();
        OnStatePanelChanged();
        foreach (var command in new[]
                 {
                     SaveSettingsCommand, DiscardChangesCommand, RestartAsAdministratorCommand,
                     RefreshStatusCommand, RefreshCurrentPageCommand, ActivateProtectionCommand,
                     DeactivateProtectionCommand
                 })
        {
            command.RaiseCanExecuteChanged();
        }
    }

    private void OnStatePanelChanged()
    {
        foreach (var property in new[]
                 {
                     nameof(IsChangingProtection), nameof(StateTitle), nameof(StateDescription), nameof(StateKind),
                     nameof(StateGlyph), nameof(StateDetailsText), nameof(HasStateDetails), nameof(ShowActivate),
                     nameof(ShowChooseCategories), nameof(ShowCheckAgain), nameof(ShowRefresh), nameof(ShowDeactivate)
                 })
        {
            OnPropertyChanged(property);
        }
    }

    // Nothing is blocked yet: the recommended categories are proposed for confirmation.
    private Task ChooseCategoriesAsync()
    {
        if (CanEditSettings)
        {
            return UseRecommendedAsync();
        }
        SelectedPageIndex = (int)AppPage.Protection;
        return Task.CompletedTask;
    }

    private Task BlockSiteAsync()
    {
        SelectedPageIndex = (int)AppPage.Protection;
        RequestFocus("BlockedDomainBox");
        return Task.CompletedTask;
    }

    private Task OpenHistoryAsync()
    {
        SelectedPageIndex = (int)AppPage.History;
        return Task.CompletedTask;
    }

    private void CancelApplyConfirmation()
    {
        _applyConfirmation?.Cancel();
    }
}
