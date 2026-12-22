using ParentalControl.Management;

namespace ParentalControl.Tests.Emulators;

// launchctl of macOS as the labs recorded it on macOS 26 (M28): a daemon of the system domain from
// unknown to loaded, restarted and unloaded. A daemon is named by its plist file, as the protection
// names its own. Its dump changes at every run (pid, counters, coalitions): print writes only the
// lines that stay the same, which the tests compare.
internal sealed class EmulatedLaunchctl(Func<string, string?> programOfPlist) : IToolEmulator
{
    public const string ToolPath = "/bin/launchctl";
    private const string Domain = "system/";

    // Label of every loaded daemon, with its plist.
    private readonly Dictionary<string, string> _loaded = new(StringComparer.Ordinal);

    public string FileName => ToolPath;

    public bool IsLoaded(string label)
    {
        return _loaded.ContainsKey(label);
    }

    // The lines of a dump that do not change from one run to the next.
    public static string StableDump(string dump)
    {
        return string.Join('\n', dump
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Where(line => line.StartsWith(Domain, StringComparison.Ordinal) ||
                           line == "}" ||
                           line.StartsWith("\tpath = ", StringComparison.Ordinal) ||
                           line.StartsWith("\ttype = ", StringComparison.Ordinal) ||
                           line.StartsWith("\tstate = ", StringComparison.Ordinal) ||
                           line.StartsWith("\tprogram = ", StringComparison.Ordinal)));
    }

    public bool Supports(IReadOnlyList<string> arguments)
    {
        return arguments switch
        {
            ["print", var target] => InSystemDomain(target),
            ["bootout", var target] => InSystemDomain(target),
            ["kickstart", "-k", var target] => InSystemDomain(target),
            ["bootstrap", "system", var plist] => plist.EndsWith(".plist", StringComparison.Ordinal),
            _ => false
        };
    }

    private static bool InSystemDomain(string target)
    {
        return target.StartsWith(Domain, StringComparison.Ordinal);
    }

    public IReadOnlyList<string> SplitRecorded(string arguments)
    {
        return arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    public Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        if (!Supports(arguments))
        {
            throw ToolEmulator.NotRecorded("launchctl", arguments);
        }

        return Task.FromResult(arguments switch
        {
            ["bootstrap", _, var plist] => Bootstrap(plist, arguments),
            ["print", var target] => Print(target[Domain.Length..]),
            ["bootout", var target] => _loaded.Remove(target[Domain.Length..])
                ? new CommandResult(0, "", "")
                : ToolEmulator.Failed("Boot-out failed: 3: No such process", 3),
            _ => _loaded.ContainsKey(arguments[^1][Domain.Length..])
                ? new CommandResult(0, "", "")
                : ToolEmulator.Failed($"Could not find service \"{arguments[^1][Domain.Length..]}\" in domain for system", 113)
        });
    }

    private CommandResult Bootstrap(string plist, IReadOnlyList<string> arguments)
    {
        if (programOfPlist(plist) is null)
        {
            throw ToolEmulator.NotRecorded("launchctl", arguments);
        }

        var label = Path.GetFileNameWithoutExtension(plist);
        if (_loaded.ContainsKey(label))
        {
            return ToolEmulator.Failed("Bootstrap failed: 5: Input/output error", 5);
        }
        _loaded[label] = plist;
        return new CommandResult(0, "", "");
    }

    private CommandResult Print(string label)
    {
        if (!_loaded.TryGetValue(label, out var plist))
        {
            return ToolEmulator.Failed($"Bad request.\nCould not find service \"{label}\" in domain for system", 113);
        }

        return ToolEmulator.Printed(
            $"{Domain}{label} = {{\n" +
            $"\tpath = {plist}\n" +
            "\ttype = LaunchDaemon\n" +
            "\tstate = running\n" +
            $"\tprogram = {programOfPlist(plist)}\n" +
            "}");
    }
}
