using System.ComponentModel;
using System.Globalization;
using ParentalControl.UI.Localization;

namespace ParentalControl.UI;

// A blocked attempt as shown in the history. Only blocks are recorded, so the item carries
// no outcome or source.
public sealed class TrackingHistoryItem
{
    public DateTimeOffset Timestamp { get; init; }
    public string Domain { get; init; } = "";
    public string Category { get; init; } = "";
    public string UserSid { get; init; } = "";
    public string UserName { get; init; } = "";
    public string CategoryName => CategoryCatalog.GetDisplayName(Category);
    // Blocks recorded before the users were tracked have no user.
    public string UserText => UserName.Length > 0 ? UserName : UiStrings.Get("UserNotRecorded");
    public string WhenText => DisplayTime.Short(Timestamp);
    public string WhenLongText => DisplayTime.Long(Timestamp);
}

public sealed record RecentBlockItem(string WhenText, string Domain, string CategoryName);

// An entry of a filter list: the key is stable, the shown name follows the language.
public sealed class FilterOption(string key, Func<string, string> describe) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Key { get; } = key;

    public string DisplayName => describe(Key);

    // Screen readers read the selected entry of a ComboBox through ToString().
    public override string ToString() => DisplayName;

    public void RefreshTexts()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayName)));
    }
}

public sealed class BlockedSiteViewModel(string domain) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Domain { get; } = domain;

    public string RemoveLabel => string.Format(
        CultureInfo.CurrentCulture,
        UiStrings.Get("RemoveSite"),
        Domain);

    public void RefreshTexts()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RemoveLabel)));
    }
}