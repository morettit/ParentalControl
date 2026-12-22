using ParentalControl.Management;

namespace ParentalControl.Tests.Emulators;

// dscl of macOS as the labs recorded it (M28): the local accounts with their UIDs, as one listing,
// and the full name of one account. A missing record fails with the error of Directory Services.
internal sealed class EmulatedDscl(IEnumerable<string> listing, IReadOnlyDictionary<string, string> realNames)
    : IToolEmulator
{
    public const string ToolPath = "/usr/bin/dscl";

    private readonly List<string> _listing = listing.ToList();

    public string FileName => ToolPath;

    // The accounts of the first listing of a transcript and the full names it read.
    public static EmulatedDscl FromRecording(IEnumerable<TranscriptEntry> entries)
    {
        var recorded = entries.Where(entry => entry.Tool == "dscl").ToList();
        var listing = recorded.FirstOrDefault(entry => entry.Arguments.SequenceEqual([".", "-list", "/Users", "UniqueID"]));
        var realNames = recorded
            .Where(entry => entry is { Arguments: [".", "-read", _, "RealName"], ExitCode: 0 })
            .ToDictionary(
                entry => entry.Arguments[2]["/Users/".Length..],
                entry => entry.Output["RealName: ".Length..],
                StringComparer.Ordinal);
        return new EmulatedDscl(listing?.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries) ?? [], realNames);
    }

    public bool Supports(IReadOnlyList<string> arguments)
    {
        return arguments is [".", "-list", "/Users", "UniqueID"] ||
               (arguments is [".", "-read", var record, "RealName"] && record.StartsWith("/Users/", StringComparison.Ordinal));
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
            throw ToolEmulator.NotRecorded("dscl", arguments);
        }
        if (arguments[1] == "-list")
        {
            return Task.FromResult(ToolEmulator.Printed(string.Join('\n', _listing)));
        }

        var name = arguments[2]["/Users/".Length..];
        if (!_listing.Any(line => line.Split(' ', 2)[0] == name))
        {
            return Task.FromResult(ToolEmulator.Failed("<dscl_cmd> DS Error: -14136 (eDSRecordNotFound)", 56));
        }
        // The labs recorded full names without spaces only, which dscl prints on the same line.
        return Task.FromResult(realNames.TryGetValue(name, out var realName) && !realName.Contains(' ')
            ? ToolEmulator.Printed("RealName: " + realName)
            : throw ToolEmulator.NotRecorded("dscl", arguments));
    }
}
