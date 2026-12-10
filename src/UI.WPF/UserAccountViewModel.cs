using System.ComponentModel;
using System.Runtime.CompilerServices;
using ParentalControl.UI.WPF.Localization;

namespace ParentalControl.UI.WPF;

// A Windows account in the users section: filtered unless it is exempt from the filter.
public sealed class UserAccountViewModel(
    string sid,
    string name,
    bool isCurrentUser,
    bool isMissing) : INotifyPropertyChanged
{
    private bool _isFiltered = true;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Sid { get; } = sid;

    public string Name { get; } = name;

    public bool IsCurrentUser { get; } = isCurrentUser;

    // Exempt in the settings, but no longer an account of this computer.
    public bool IsMissing { get; } = isMissing;

    public bool IsFiltered
    {
        get => _isFiltered;
        set
        {
            _isFiltered = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StateText));
        }
    }

    public string StateText => UiStrings.Get(IsFiltered ? "UserFiltered" : "UserExempt");

    public string DetailText
    {
        get
        {
            if (IsCurrentUser)
            {
                return UiStrings.Get("UserYou");
            }
            return IsMissing ? UiStrings.Get("UserMissing") : "";
        }
    }

    public bool HasDetail => IsCurrentUser || IsMissing;

    public void RefreshTexts()
    {
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(DetailText));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
