using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json.Nodes;
using ParentalControl.Configuration;
using ParentalControl.UI.WPF.Localization;

namespace ParentalControl.UI.WPF;

// Who the filter applies to: every account of the computer is filtered unless it is exempt,
// and the categories marked for everyone are blocked for the exempt accounts too.
public sealed partial class MainViewModel
{
    private const string UserFilterModeField = "UserFilterMode";
    private const string SitesForEveryoneField = "SitesForEveryone";
    private static readonly (string Sid, string Name, bool Exempt)[] SampleUsers =
    [
        ("S-1-5-21-1111111111-2222222222-3333333333-1001", "Mamma", true),
        ("S-1-5-21-1111111111-2222222222-3333333333-1002", "Papà", true),
        ("S-1-5-21-1111111111-2222222222-3333333333-1003", "Marco", false),
        ("S-1-5-21-1111111111-2222222222-3333333333-1004", "Giulia", false)
    ];

    private FilterOption? _selectedUserFilterMode;
    private bool _sitesForEveryone;
    private string? _currentUserSid;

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
        OnPropertyChanged(nameof(ExemptNoticeText));
        OnPropertyChanged(nameof(HasExemptNotice));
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
    }

    private static bool IsSameSid(string? first, string? second)
    {
        return first is not null && string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
    }
}
