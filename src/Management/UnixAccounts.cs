using System.Globalization;

namespace ParentalControl.Management;

// Linux and macOS identify accounts by a numeric UID. Samba and Windows Services for NFS map it to
// the SID S-1-22-1-<uid>: written that way, the settings, the history and the interface keep
// identifying accounts by SID on every system, and appsettings.json and the database do not change.
public static class UnixAccounts
{
    private const string Prefix = "S-1-22-1-";

    public static string SidFor(uint uid)
    {
        return Prefix + uid.ToString(CultureInfo.InvariantCulture);
    }

    public static bool TryGetUid(string? sid, out uint uid)
    {
        uid = 0;
        return sid is not null &&
               sid.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) &&
               uint.TryParse(sid.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out uid);
    }

    // Lines of `getent passwd`, seven fields separated by colons: name, a placeholder, UID, GID,
    // full name and contacts, home, shell. People sign in with the accounts whose UID lies between
    // UID_MIN and UID_MAX of /etc/login.defs and whose shell lets them in.
    public static IReadOnlyList<UserAccountEntry> ParsePasswd(
        string passwd,
        uint minUid = 1000,
        uint maxUid = 60000)
    {
        var accounts = new List<UserAccountEntry>();
        foreach (var line in passwd.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = line.Split(':');
            if (fields.Length < 7 ||
                !uint.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var uid) ||
                uid < minUid || uid > maxUid ||
                fields[6].EndsWith("/nologin", StringComparison.Ordinal) ||
                fields[6].EndsWith("/false", StringComparison.Ordinal))
            {
                continue;
            }

            var fullName = fields[4].Split(',')[0].Trim();
            accounts.Add(new UserAccountEntry(SidFor(uid), fields[0], fullName.Length > 0 ? fullName : fields[0]));
        }
        return accounts;
    }

    // Lines of `dscl . -list /Users UniqueID`: a name and its UID. macOS gives people UIDs from
    // 501, and names its service accounts with a leading underscore.
    public static IReadOnlyList<UserAccountEntry> ParseDsclUsers(string output, uint minUid = 501)
    {
        var accounts = new List<UserAccountEntry>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 2 ||
                fields[0].StartsWith('_') ||
                !uint.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var uid) ||
                uid < minUid)
            {
                continue;
            }

            accounts.Add(new UserAccountEntry(SidFor(uid), fields[0], fields[0]));
        }
        return accounts;
    }
}

// An account that people sign in with: its SID, its sign-in name and the name shown to them.
public sealed record UserAccountEntry(string Sid, string UserName, string DisplayName);
