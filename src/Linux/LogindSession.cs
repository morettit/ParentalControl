using System.Globalization;
using ParentalControl.Management;
using ParentalControl.Platform;

namespace ParentalControl.Linux;

// A session as sd-login describes it: its name, the account, the class, the seat and whether it
// is in the foreground of its seat.
public sealed record LogindSession(string Id, uint Uid, string? Class, string? Seat, bool IsActive)
{
    public const string ConsoleSeat = "seat0";

    // Greeters, lock screens and background sessions have nobody in front of them: only the
    // class "user" counts. The console is seat0; a session over SSH has no seat, is always
    // active and counts with the others, which keeps the filter while a filtered user is in.
    public static IReadOnlyList<UserSession> ToUserSessions(
        IEnumerable<LogindSession> sessions,
        Func<uint, string?> userName)
    {
        return sessions
            .Where(session => session.Class == "user")
            .Select(session => new UserSession(
                session.Id,
                UnixAccounts.SidFor(session.Uid),
                userName(session.Uid) ?? session.Uid.ToString(CultureInfo.InvariantCulture),
                session.IsActive,
                session.Seat == ConsoleSeat))
            .ToArray();
    }
}
