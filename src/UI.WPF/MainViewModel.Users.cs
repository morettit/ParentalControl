using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json.Nodes;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.UI.WPF.Localization;

namespace ParentalControl.UI.WPF;

// Who the filter applies to: every account of the computer is filtered unless it is exempt,
// and the categories marked for everyone are blocked for the exempt accounts too.
public sealed partial class MainViewModel
{
    private const string UserFilterModeField = "UserFilterMode";
    private const string SitesForEveryoneField = "SitesForEveryone";
    private const string LockBrowsersField = "LockBrowsers";
    private static readonly (string Sid, string Name, bool Exempt)[] SampleUsers =
    [
        ("S-1-5-21-1111111111-2222222222-3333333333-1001", "Mamma", true),
        ("S-1-5-21-1111111111-2222222222-3333333333-1002", "Papà", true),
        ("S-1-5-21-1111111111-2222222222-3333333333-1003", "Marco", false),
        ("S-1-5-21-1111111111-2222222222-3333333333-1004", "Giulia", false)
    ];

    private FilterOption? _selectedUserFilterMode;
    private bool _sitesForEveryone;
    private bool _lockBrowsers;
    private string? _currentUserSid;
    private BrowserPolicyStatus? _browserPolicyStatus;

    public ObservableCollection<UserAccountViewModel> Users { get; } = [];

    public ObservableCollection<FilterOption> UserFilterModeOptions { get; } = [];

    public FilterOption? SelectedUserFilterMode
    {
        get => _selectedUserFilterMode;
        set
        {
            _selectedUserFilterMode = value;
            OnPropertyChanged();
            OnSettingsEdited();
        }
    }

    public bool SitesForEveryone
    {
        get => _sitesForEveryone;
        set
        {
            _sitesForEveryone = value;
            OnPropertyChanged();
            OnSettingsEdited();
        }
    }

    public bool LockBrowsers
    {
        get => _lockBrowsers;
        set
        {
            _lockBrowsers = value;
            OnPropertyChanged();
            OnSettingsEdited();
        }
    }

    // What the running protection reports about the browsers of the filtered accounts: the
    // accounts that have the policies, or that they come with the next sign-in.
    public string BrowserLockStatusText
    {
        get
        {
            if (!IsProtectionInstalled || _browserPolicyStatus is null || !_options.Users.LockBrowsers)
            {
                return "";
            }

            var accounts = _browserPolicyStatus.Users.Select(DescribeAccount).ToArray();
            if (accounts.Length > 0)
            {
                return Format("BrowserLockApplied", string.Join(", ", accounts));
            }
            return _browserPolicyStatus.Failed.Count == 0 ? UiStrings.Get("BrowserLockPending") : "";
        }
    }

    public bool HasBrowserLockStatus => BrowserLockStatusText.Length > 0;

    // Applied, rather than waiting for the filtered accounts to sign in.
    public bool IsBrowserLockApplied => HasBrowserLockStatus && _browserPolicyStatus is { Users.Count: > 0 };

    // Filtered accounts the protection could not lock: someone changed their registry.
    public string BrowserLockFailedText => IsProtectionInstalled &&
                                           _options.Users.LockBrowsers &&
                                           _browserPolicyStatus is { Failed.Count: > 0 } status
        ? Format("BrowserLockFailed", string.Join(", ", status.Failed.Select(DescribeAccount)))
        : "";

    public bool HasBrowserLockFailures => BrowserLockFailedText.Length > 0;

    public string BrowsersFoundText => IsProtectionInstalled && _browserPolicyStatus is { Browsers.Count: > 0 } status
        ? Format("BrowsersFound", string.Join(", ", status.Browsers))
        : "";

    public bool HasBrowsersFound => BrowsersFoundText.Length > 0;

    // Browsers without policies keep their secure DNS and built-in VPNs: only the filter bypass
    // category can stop those, by blocking the servers they rely on.
    public string UnmanagedBrowsersText => IsProtectionInstalled && _browserPolicyStatus is { Unmanaged.Count: > 0 } status
        ? Format("BrowserLockUnmanaged", string.Join(", ", status.Unmanaged))
        : "";

    public bool HasUnmanagedBrowsers => UnmanagedBrowsersText.Length > 0;

    public bool HasBrowserLockDetails =>
        HasBrowserLockStatus || HasBrowserLockFailures || HasBrowsersFound || HasUnmanagedBrowsers;

    private bool IsProtectionInstalled =>
        _installation is ProtectionInstallation.Service or ProtectionInstallation.Task;

    // Read from the saved settings, so that parents see why the filter does not apply to them.
    public string ExemptNoticeText
    {
        get
        {
            if (_options.Users.IsExempt(_currentUserSid))
            {
                return UiStrings.Get("ExemptNoticeSelf");
            }

            var names = _options.Users.Exempt
                .Where(user => !string.IsNullOrWhiteSpace(user.Sid))
                .Select(user => string.IsNullOrWhiteSpace(user.Name) ? user.Sid : user.Name)
                .ToArray();
            return names.Length == 0 ? "" : Format("ExemptNoticeOthers", string.Join(", ", names));
        }
    }

    public bool HasExemptNotice => ExemptNoticeText.Length > 0;

    private void InitializeUserFilterModes()
    {
        foreach (var mode in Enum.GetNames<UserFilterMode>())
        {
            UserFilterModeOptions.Add(new FilterOption(mode, key => UiStrings.Get("UserFilterMode." + key)));
        }
    }

    // The accounts of the computer, followed by the exempt ones that no longer exist, which can
    // still be filtered again to remove them from the settings.
    private void LoadUsersIntoEditor()
    {
        var accounts = ReadAccounts();
        var missing = _options.Users.Exempt
            .Where(user => !string.IsNullOrWhiteSpace(user.Sid) &&
                           !accounts.Any(account => IsSameSid(account.Sid, user.Sid)))
            .Select(user => new UserAccountViewModel(
                user.Sid,
                string.IsNullOrWhiteSpace(user.Name) ? user.Sid : user.Name,
                IsSameSid(user.Sid, _currentUserSid),
                isMissing: true));
        ShowUsers(accounts
            .Select(account => new UserAccountViewModel(
                account.Sid,
                account.Name,
                IsSameSid(account.Sid, _currentUserSid),
                isMissing: false))
            .OrderBy(user => user.Name, StringComparer.CurrentCultureIgnoreCase)
            .Concat(missing.OrderBy(user => user.Name, StringComparer.CurrentCultureIgnoreCase)),
            _options.Users.IsExempt);

        SelectedUserFilterMode = UserFilterModeOptions.FirstOrDefault(option =>
                                     option.Key == _options.Users.Mode.ToString())
                                 ?? UserFilterModeOptions[0];
        SitesForEveryone = _options.Users.AppliesToEveryone(ProtectionOptions.ManualCategory);
        LockBrowsers = _options.Users.LockBrowsers;
        OnPropertyChanged(nameof(ExemptNoticeText));
        OnPropertyChanged(nameof(HasExemptNotice));
        RefreshBrowserPolicyStatus();
    }

    // status.json is written by the protection next to the settings it reads.
    private void RefreshBrowserPolicyStatus()
    {
        if (!_isCaptureMode)
        {
            _browserPolicyStatus = new ServiceStatusFile(InstallationPaths.ResolveStatusPath(_settingsPath))
                .Read()?.BrowserPolicies;
        }
        OnPropertyChanged(nameof(BrowserLockStatusText));
        OnPropertyChanged(nameof(HasBrowserLockStatus));
        OnPropertyChanged(nameof(IsBrowserLockApplied));
        OnPropertyChanged(nameof(BrowserLockFailedText));
        OnPropertyChanged(nameof(HasBrowserLockFailures));
        OnPropertyChanged(nameof(BrowsersFoundText));
        OnPropertyChanged(nameof(HasBrowsersFound));
        OnPropertyChanged(nameof(UnmanagedBrowsersText));
        OnPropertyChanged(nameof(HasUnmanagedBrowsers));
        OnPropertyChanged(nameof(HasBrowserLockDetails));
    }

    private string DescribeAccount(string sid)
    {
        return Users.FirstOrDefault(user => IsSameSid(user.Sid, sid))?.Name ?? sid;
    }

    private void ShowUsers(IEnumerable<UserAccountViewModel> users, Func<string, bool> isExempt)
    {
        foreach (var user in Users)
        {
            user.PropertyChanged -= OnUserPropertyChanged;
        }
        Users.Clear();
        foreach (var user in users)
        {
            user.IsFiltered = !isExempt(user.Sid);
            user.PropertyChanged += OnUserPropertyChanged;
            Users.Add(user);
        }
    }

    // Without the list of accounts the interface still offers the one it runs in.
    private IReadOnlyList<UserAccount> ReadAccounts()
    {
        try
        {
            return _services.Accounts.List();
        }
        catch (Win32Exception)
        {
            return _services.Accounts.Current is { } current ? [current] : [];
        }
    }

    private void OnUserPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UserAccountViewModel.IsFiltered))
        {
            OnSettingsEdited();
        }
    }

    private void AddUserFields(Dictionary<string, string> fields)
    {
        fields[UserFilterModeField] = SelectedUserFilterMode?.Key ?? "";
        fields[SitesForEveryoneField] = SitesForEveryone ? "true" : "false";
        fields[LockBrowsersField] = LockBrowsers ? "true" : "false";
    }

    private Dictionary<string, string> CaptureExemptUsers()
    {
        return Users
            .Where(user => !user.IsFiltered)
            .GroupBy(user => user.Sid, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Name, StringComparer.OrdinalIgnoreCase);
    }

    private void WriteUsersSettings(JsonObject parental)
    {
        var users = GetOrCreateObject(parental, "Users");
        users["Mode"] = SelectedUserFilterMode?.Key ?? nameof(UserFilterMode.ActiveSession);
        users["Exempt"] = new JsonArray(Users
            .Where(user => !user.IsFiltered)
            .Select(user => (JsonNode?)new JsonObject
            {
                ["Sid"] = user.Sid,
                ["Name"] = user.Name
            })
            .ToArray());

        var everyone = Categories
            .Where(category => category.ForEveryone)
            .Select(category => category.Name.Trim());
        if (SitesForEveryone)
        {
            everyone = everyone.Prepend(ProtectionOptions.ManualCategory);
        }
        users["Everyone"] = new JsonArray(everyone
            .Select(category => (JsonNode?)JsonValue.Create(category))
            .ToArray());
        users["LockBrowsers"] = LockBrowsers;
    }

    // Sample accounts for the screenshots: the parents are exempt, the children are filtered.
    private void ShowSampleUsers()
    {
        _currentUserSid = SampleUsers[0].Sid;
        _options.Users.Exempt = SampleUsers
            .Where(user => user.Exempt)
            .Select(user => new ExemptUserOptions { Sid = user.Sid, Name = user.Name })
            .ToArray();
        ShowUsers(
            SampleUsers.Select(user => new UserAccountViewModel(
                user.Sid,
                user.Name,
                IsSameSid(user.Sid, _currentUserSid),
                isMissing: false)),
            _options.Users.IsExempt);
        if (Categories.FirstOrDefault(category => category.Name == "malware") is { } malware)
        {
            malware.ForEveryone = true;
        }

        // The protection reports that the children's browsers already have the policies, except
        // the one that accepts none.
        _browserPolicyStatus = new BrowserPolicyStatus
        {
            Users = SampleUsers.Where(user => !user.Exempt).Select(user => user.Sid).ToArray(),
            Browsers = ["Chrome", "Edge", "Firefox", "Opera"],
            Unmanaged = ["Opera"]
        };
    }

    private static bool IsSameSid(string? first, string? second)
    {
        return first is not null && string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
    }
}
