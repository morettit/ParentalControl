using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ParentalControl.UI.Localization;

namespace ParentalControl.UI;

// IDataErrorInfo for WPF, INotifyDataErrorInfo for Avalonia: the same two validations.
public sealed partial class CategorySettingViewModel : INotifyPropertyChanged, IDataErrorInfo, INotifyDataErrorInfo
{
    private static readonly string[] ValidatedFields = [nameof(Name), nameof(UrlsText)];
    private static int _lastId;
    private string _name = "";
    private bool _enabled;
    private bool _forEveryone;
    private string _urlsText = "";

    public CategorySettingViewModel()
        : this(isPredefined: false)
    {
    }

    public CategorySettingViewModel(bool isPredefined)
    {
        IsPredefined = isPredefined;
        Id = Interlocked.Increment(ref _lastId);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    // Identifies the category across renames when looking for unsaved changes.
    public int Id { get; }

    // Predefined categories keep their key: only custom ones can be renamed or removed.
    public bool IsPredefined { get; }

    public bool IsCustom => !IsPredefined;

    public bool IsRecommended => IsPredefined && CategoryCatalog.IsRecommended(Name);

    // Set by the owner to reject a name already used by another category.
    public Func<CategorySettingViewModel, string, bool>? IsNameTaken { get; set; }

    public string Name
    {
        get => _name;
        set
        {
            _name = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DisplayName));
        }
    }

    public string DisplayName => IsPredefined
        ? CategoryCatalog.GetDisplayName(Name)
        : Name;

    // Screen readers read an entry of the list of categories through ToString().
    public override string ToString() => DisplayName;

    public string Description => CategoryCatalog.GetDescription(IsPredefined ? Name : "");

    public bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StateText));
            // An enabled category needs at least one source.
            OnPropertyChanged(nameof(UrlsText));
        }
    }

    public string StateText => UiStrings.Get(Enabled ? "ToggleOn" : "ToggleOff");

    // Blocked for the exempt users too, while the category is enabled.
    public bool ForEveryone
    {
        get => _forEveryone;
        set
        {
            _forEveryone = value;
            OnPropertyChanged();
        }
    }

    public string UrlsText
    {
        get => _urlsText;
        set
        {
            _urlsText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SourceCountText));
        }
    }

    public IReadOnlyList<string> Urls => UrlsText.Split(
        ['\r', '\n'],
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public string SourceCountText => Urls.Count == 1
        ? UiStrings.Get("SourceCountOne")
        : string.Format(CultureInfo.CurrentCulture, UiStrings.Get("SourceCountMany"), Urls.Count);

    public IEnumerable<string> ValidationErrors =>
        new[] { this[nameof(Name)], this[nameof(UrlsText)] }
            .Where(error => error.Length > 0);

    public string Error => string.Join(Environment.NewLine, ValidationErrors);

    public string this[string columnName] =>
        columnName switch
        {
            nameof(Name) => ValidateName(),
            nameof(UrlsText) => ValidateUrls(),
            _ => ""
        };

    public bool HasErrors => ValidationErrors.Any();

    public IEnumerable GetErrors(string? propertyName)
    {
        return propertyName is not null && this[propertyName] is { Length: > 0 } error
            ? new[] { error }
            : Array.Empty<string>();
    }

    public void RefreshTexts()
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(SourceCountText));
        // The messages of the errors follow the language too.
        foreach (var field in ValidatedFields)
        {
            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(field));
        }
    }

    private string ValidateName()
    {
        if (IsPredefined)
        {
            return "";
        }

        var name = Name.Trim();
        if (name.Length == 0)
        {
            return UiStrings.Get("ValidationCategoryName");
        }
        if (!CustomNameRegex().IsMatch(name))
        {
            return UiStrings.Get("ValidationCategoryNameFormat");
        }
        if (CategoryCatalog.IsReserved(name))
        {
            return UiStrings.Get("ValidationCategoryNameReserved");
        }
        return IsNameTaken?.Invoke(this, name) == true
            ? UiStrings.Get("ValidationCategoryNameTaken")
            : "";
    }

    private string ValidateUrls()
    {
        var invalid = Urls.FirstOrDefault(url =>
            !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https"));
        if (invalid is not null)
        {
            return string.Format(
                CultureInfo.CurrentCulture,
                UiStrings.Get("ValidationCategoryUrl"),
                invalid);
        }
        return Enabled && Urls.Count == 0
            ? UiStrings.Get("ValidationCategoryNoSources")
            : "";
    }

    // Letters, digits, spaces, dots, hyphens and underscores: the name becomes a settings key,
    // where a colon would be read as a section separator.
    [GeneratedRegex(@"^[\p{L}\p{N}][\p{L}\p{N} ._\-]{0,39}$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex CustomNameRegex();

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        if (propertyName is not null && ValidatedFields.Contains(propertyName))
        {
            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propertyName));
        }
    }
}
