using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace ParentalControl.Windows;

// A Windows session with a signed-in user.
public sealed record UserSession(
    int SessionId,
    string? UserSid,
    string UserName,
    bool IsActive,
    bool IsConsole);

public interface IUserSessionSource
{
    IReadOnlyList<UserSession> GetSessions();
}

// Reads the signed-in users through the Remote Desktop Services API, which also describes the
// console sessions of Windows client editions (fast user switching).
public sealed class WindowsUserSessions : IUserSessionSource
{
    private const int ActiveState = 0;
    private const int UserNameInfo = 5;
    private const int DomainNameInfo = 7;
    private static readonly IntPtr CurrentServer = IntPtr.Zero;

    public IReadOnlyList<UserSession> GetSessions()
    {
        var consoleSession = unchecked((int)WTSGetActiveConsoleSessionId());
        var sessions = new List<UserSession>();
        foreach (var (sessionId, state) in EnumerateSessions())
        {
            var userName = QuerySessionText(sessionId, UserNameInfo);
            if (userName.Length == 0)
            {
                // Services, listeners and the sign-in screen have no user.
                continue;
            }

            var domain = QuerySessionText(sessionId, DomainNameInfo);
            sessions.Add(new UserSession(
                sessionId,
                ResolveSid(sessionId, domain, userName),
                userName,
                state == ActiveState,
                sessionId == consoleSession));
        }
        return sessions;
    }

    // Every session with its connection state, including the sessions without a user.
    public static IReadOnlyList<(int SessionId, int State)> EnumerateSessions()
    {
        if (!WTSEnumerateSessions(CurrentServer, 0, 1, out var buffer, out var count))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        try
        {
            var size = Marshal.SizeOf<SessionInfo>();
            var sessions = new List<(int SessionId, int State)>(count);
            for (var index = 0; index < count; index++)
            {
                var info = Marshal.PtrToStructure<SessionInfo>(buffer + index * size);
                sessions.Add((info.SessionId, info.State));
            }
            return sessions;
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    private static string QuerySessionText(int sessionId, int infoClass)
    {
        if (!WTSQuerySessionInformation(CurrentServer, sessionId, infoClass, out var buffer, out _))
        {
            return "";
        }

        try
        {
            return Marshal.PtrToStringUni(buffer) ?? "";
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    // The protection runs as SYSTEM and reads the SID from the token of the session; without
    // that privilege, as in tests, the account name is translated instead.
    private static string? ResolveSid(int sessionId, string domain, string userName)
    {
        if (WTSQueryUserToken(sessionId, out var token))
        {
            try
            {
                using var identity = new WindowsIdentity(token);
                return identity.User?.Value;
            }
            finally
            {
                CloseHandle(token);
            }
        }

        try
        {
            var account = domain.Length == 0
                ? new NTAccount(userName)
                : new NTAccount(domain, userName);
            return account.Translate(typeof(SecurityIdentifier)).Value;
        }
        catch (SystemException)
        {
            // An account that cannot be resolved is treated as an unknown, filtered user.
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SessionInfo
    {
        public int SessionId;
        public IntPtr WinStationName;
        public int State;
    }

    [DllImport("wtsapi32.dll", EntryPoint = "WTSEnumerateSessionsW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSEnumerateSessions(
        IntPtr server,
        int reserved,
        int version,
        out IntPtr sessionInfo,
        out int count);

    [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSQuerySessionInformation(
        IntPtr server,
        int sessionId,
        int infoClass,
        out IntPtr buffer,
        out int bytesReturned);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSQueryUserToken(int sessionId, out IntPtr token);

    [DllImport("wtsapi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void WTSFreeMemory(IntPtr memory);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint WTSGetActiveConsoleSessionId();

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
