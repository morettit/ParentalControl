using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using ParentalControl.Platform;

namespace ParentalControl.Linux;

// Who is at the computer, from sd-login: the public and stable API of libsystemd for sessions and
// seats. It reads the files of logind in /run without starting a process, so it suits a check
// every few seconds. The decisions are in LogindSession, which the tests check everywhere.
[SupportedOSPlatform("linux")]
public sealed partial class LogindUserSessions(Func<uint, string?> userName) : IUserSessionSource
{
    private const string Libsystemd = "libsystemd.so.0";
    private const string Libc = "libc";

    public LogindUserSessions() : this(UnixUserNames.Resolve)
    {
    }

    public IReadOnlyList<UserSession> GetSessions()
    {
        var count = sd_get_sessions(out var list);
        if (count < 0)
        {
            throw new Win32Exception(-count);
        }

        var sessions = new List<LogindSession>(count);
        try
        {
            for (var index = 0; index < count; index++)
            {
                var id = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(list, index * IntPtr.Size))!;
                // A session that ended meanwhile is no longer there.
                if (sd_session_get_uid(id, out var uid) < 0)
                {
                    continue;
                }

                sessions.Add(new LogindSession(
                    id,
                    uid,
                    TakeString(sd_session_get_class(id, out var kind), kind),
                    TakeString(sd_session_get_seat(id, out var seat), seat),
                    sd_session_is_active(id) > 0));
            }
        }
        finally
        {
            if (list != IntPtr.Zero)
            {
                for (var index = 0; index < count; index++)
                {
                    free(Marshal.ReadIntPtr(list, index * IntPtr.Size));
                }
                free(list);
            }
        }
        return LogindSession.ToUserSessions(sessions, userName);
    }

    // sd-login returns strings that the caller frees.
    private static string? TakeString(int result, IntPtr value)
    {
        if (result < 0)
        {
            return null;
        }
        try
        {
            return Marshal.PtrToStringUTF8(value);
        }
        finally
        {
            free(value);
        }
    }

    [LibraryImport(Libsystemd)]
    private static partial int sd_get_sessions(out IntPtr sessions);

    [LibraryImport(Libsystemd, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int sd_session_get_uid(string session, out uint uid);

    [LibraryImport(Libsystemd, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int sd_session_get_class(string session, out IntPtr kind);

    [LibraryImport(Libsystemd, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int sd_session_get_seat(string session, out IntPtr seat);

    [LibraryImport(Libsystemd, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int sd_session_is_active(string session);

    [LibraryImport(Libc)]
    private static partial void free(IntPtr pointer);
}
