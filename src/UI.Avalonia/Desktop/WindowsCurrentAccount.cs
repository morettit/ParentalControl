using System.Runtime.Versioning;
using System.Security.Principal;

namespace ParentalControl.UI.Avalonia.Desktop;

// Windows ships the WPF interface, which lists every local account: this one, run there only
// while it is developed, knows the account running it.
[SupportedOSPlatform("windows")]
public sealed class WindowsCurrentAccount : IUserAccounts
{
    public UserAccount? Current
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity.User is { } sid ? new UserAccount(sid.Value, Environment.UserName) : null;
        }
    }

    public IReadOnlyList<UserAccount> List()
    {
        return Current is { } current ? [current] : [];
    }
}
