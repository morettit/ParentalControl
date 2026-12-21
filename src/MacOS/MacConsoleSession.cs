using ParentalControl.Management;
using ParentalControl.Platform;

namespace ParentalControl.MacOS;

// The account in front of the screen of a Mac, as the System Configuration framework names it
// (M14). With fast user switching the other accounts stay signed in, in the background, and only
// the one at the console counts: AnySession works as ActiveSession on macOS. The sign-in window
// owns the console between two users, and root never sits at it.
public static class MacConsoleSession
{
    public const string SignInWindow = "loginwindow";

    public static IReadOnlyList<UserSession> ToUserSessions(string? userName, uint uid)
    {
        return string.IsNullOrEmpty(userName) || userName == SignInWindow || uid == 0
            ? []
            : [new UserSession("console", UnixAccounts.SidFor(uid), userName, IsActive: true, IsConsole: true)];
    }
}
