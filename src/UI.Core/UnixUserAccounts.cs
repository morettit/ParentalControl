using System.Globalization;
using ParentalControl.Management;

namespace ParentalControl.UI;

// The accounts that people sign in with on Linux (getent passwd) and macOS (dscl), identified by
// the SIDs S-1-22-1-<uid> of UnixAccounts. The account running the interface is always listed,
// also when its UID lies outside the range of people, as on Windows.
public sealed class UnixUserAccounts : IUserAccounts
{
    public const string Getent = "/usr/bin/getent";
    public const string Dscl = "/usr/bin/dscl";

    private const string RealNamePrefix = "RealName:";

    private readonly ICommandRunner _commands;
    private readonly bool _macOS;
    private readonly string _userName;
    private readonly Lazy<UserAccount?> _current;

    public UnixUserAccounts(ICommandRunner commands, bool macOS, string userName)
    {
        _commands = commands;
        _macOS = macOS;
        _userName = userName;
        _current = new Lazy<UserAccount?>(ReadCurrent);
    }

    // Null when the account cannot be read: the interface then lists no account as its own.
    public UserAccount? Current => _current.Value;

    public IReadOnlyList<UserAccount> List()
    {
        var accounts = _macOS ? ListMacAccounts() : ListLinuxAccounts();
        if (Current is { } current && accounts.TrueForAll(account => account.Sid != current.Sid))
        {
            accounts.Add(current);
        }
        return accounts;
    }

    private List<UserAccount> ListLinuxAccounts()
    {
        var passwd = Run(Getent, ["passwd"]);
        return passwd.ExitCode == 0
            ? UnixAccounts.ParsePasswd(passwd.StandardOutput)
                .Select(entry => new UserAccount(entry.Sid, entry.DisplayName))
                .ToList()
            : [];
    }

    private List<UserAccount> ListMacAccounts()
    {
        var listing = Run(Dscl, [".", "-list", "/Users", "UniqueID"]);
        return listing.ExitCode == 0
            ? UnixAccounts.ParseDsclUsers(listing.StandardOutput)
                .Select(entry => new UserAccount(entry.Sid, ReadMacRealName(entry.UserName) ?? entry.UserName))
                .ToList()
            : [];
    }

    private UserAccount? ReadCurrent()
    {
        try
        {
            return _macOS ? ReadCurrentMacAccount() : ReadCurrentLinuxAccount();
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    // One line of the passwd database: name, placeholder, UID, GID, full name, home, shell.
    private UserAccount? ReadCurrentLinuxAccount()
    {
        var line = Run(Getent, ["passwd", _userName]);
        var fields = line.StandardOutput.Trim().Split(':');
        if (line.ExitCode != 0 || fields.Length < 7 || !TryParseUid(fields[2], out var uid))
        {
            return null;
        }

        var fullName = fields[4].Split(',')[0].Trim();
        return new UserAccount(UnixAccounts.SidFor(uid), fullName.Length > 0 ? fullName : _userName);
    }

    // The listing names every account, also those with a UID outside the range of people.
    private UserAccount? ReadCurrentMacAccount()
    {
        var listing = Run(Dscl, [".", "-list", "/Users", "UniqueID"]);
        var fields = listing.StandardOutput
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(entry => entry.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .FirstOrDefault(entry => entry.Length == 2 && entry[0] == _userName);
        return listing.ExitCode == 0 && fields is not null && TryParseUid(fields[1], out var uid)
            ? new UserAccount(UnixAccounts.SidFor(uid), ReadMacRealName(_userName) ?? _userName)
            : null;
    }

    // dscl prints a full name on the line of its key, or on the next line when it has spaces.
    private string? ReadMacRealName(string userName)
    {
        var read = Run(Dscl, [".", "-read", "/Users/" + userName, "RealName"]);
        var text = read.StandardOutput.Trim();
        if (read.ExitCode != 0 || !text.StartsWith(RealNamePrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var realName = text[RealNamePrefix.Length..].Trim();
        return realName.Length > 0 ? realName : null;
    }

    // The tools answer at once; they run on the thread pool, so that waiting for them never
    // blocks the thread of the interface on its own continuations.
    private CommandResult Run(string tool, IReadOnlyList<string> arguments)
    {
        return Task.Run(() => _commands.RunAsync(tool, arguments)).GetAwaiter().GetResult();
    }

    private static bool TryParseUid(string text, out uint uid)
    {
        return uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out uid);
    }
}
