using ParentalControl.Configuration;
using ParentalControl.Platform;
using ParentalControl.Tracking;

namespace ParentalControl.Application;

// Decides which blocks apply from the users signed in to the computer. Accounts that cannot be
// identified and the moments without anyone at the computer get every block.
public static class UserFilterPolicy
{
    public static FilterScope Decide(UserFilterOptions options, IReadOnlyList<UserSession> sessions)
    {
        var active = sessions
            .Where(session => session.IsActive)
            .OrderByDescending(session => session.IsConsole)
            .ToArray();
        var current = active.FirstOrDefault();
        var userSid = current?.UserSid ?? "";
        var userName = current?.UserName ?? "";

        var considered = options.Mode == UserFilterMode.AnySession ? sessions : active;
        var onlyExempt = options.HasExemptions &&
                         considered.Count > 0 &&
                         considered.All(session => options.IsExempt(session.UserSid));
        return onlyExempt
            ? new FilterScope(false, options.Everyone, userSid, userName)
            : new FilterScope(true, [], userSid, userName);
    }
}
