using ParentalControl.Management;

namespace ParentalControl.Tests.Emulators;

// getent of glibc as the labs recorded it (M28): the passwd database, whole or one account. An
// unknown name prints nothing and exits with 2.
internal sealed class EmulatedGetent(IEnumerable<string> passwdLines) : IToolEmulator
{
    public const string ToolPath = "/usr/bin/getent";

    private readonly List<string> _lines = passwdLines.ToList();

    public string FileName => ToolPath;

    // The accounts of the first listing of a transcript.
    public static EmulatedGetent FromFirstListing(IEnumerable<TranscriptEntry> entries)
    {
        var listing = entries.First(entry => entry.Tool == "getent" && entry.Arguments.SequenceEqual(["passwd"]));
        return new EmulatedGetent(listing.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    public bool Supports(IReadOnlyList<string> arguments)
    {
        return arguments is ["passwd"] or ["passwd", _];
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
            throw ToolEmulator.NotRecorded("getent", arguments);
        }
        if (arguments.Count == 1)
        {
            return Task.FromResult(ToolEmulator.Printed(string.Join('\n', _lines)));
        }

        var line = _lines.FirstOrDefault(entry => entry.Split(':')[0] == arguments[1]);
        return Task.FromResult(line is null ? new CommandResult(2, "", "") : ToolEmulator.Printed(line));
    }
}
