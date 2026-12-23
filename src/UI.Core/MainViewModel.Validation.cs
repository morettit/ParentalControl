using System.Collections;
using System.ComponentModel;

namespace ParentalControl.UI;

// The validation of IDataErrorInfo, which WPF reads, also as INotifyDataErrorInfo, which Avalonia
// reads: the error of a field changes with the field, and with the language of its text.
public sealed partial class MainViewModel : INotifyDataErrorInfo
{
    private static readonly string[] ValidatedFields =
    [
        nameof(RefreshIntervalText),
        nameof(UpstreamDns),
        nameof(DatabasePath),
        nameof(BackupDirectory),
        nameof(BackupCountText),
        nameof(BlockedDomain)
    ];

    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    public bool HasErrors => ValidatedFields.Any(name => this[name].Length > 0);

    public IEnumerable GetErrors(string? propertyName)
    {
        return propertyName is not null && this[propertyName] is { Length: > 0 } error
            ? new[] { error }
            : Array.Empty<string>();
    }

    // An empty name means that every property changed, as after a change of language.
    private void RaiseErrorsChanged(string? propertyName)
    {
        foreach (var name in ValidatedFields)
        {
            if (string.IsNullOrEmpty(propertyName) || name == propertyName)
            {
                ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(name));
            }
        }
    }
}
