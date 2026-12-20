using ParentalControl.Management;

namespace ParentalControl.Tests.Emulators;

// profiles of macOS as the labs recorded it on runners without configuration profiles or MDM
// (Transcripts/macos/*/sonda.txt and browser.txt). Since macOS 11 it refuses to install a
// profile, only System Settings can, and says so on its standard output.
internal sealed class EmulatedProfiles : IToolEmulator
{
    public const string ToolPath = "/usr/bin/profiles";

    public string FileName => ToolPath;

    public bool Supports(IReadOnlyList<string> arguments)
    {
        return arguments is ["list"] or ["show", "-type", "configuration"] or ["status", "-type", "enrollment"]
            or ["install", "-path", _];
    }

    // The recorded paths have no spaces, but a profile to install may: it ends the line.
    public IReadOnlyList<string> SplitRecorded(string arguments)
    {
        var words = arguments.Split(' ');
        return words is ["install", "-path", ..] ? ["install", "-path", string.Join(' ', words[2..])] : words;
    }

    public Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        Assert.Equal(ToolPath, fileName);
        var result = arguments switch
        {
            ["list"] or ["show", "-type", "configuration"] =>
                ToolEmulator.Printed("There are no configuration profiles installed in the system domain"),
            ["status", "-type", "enrollment"] => ToolEmulator.Printed("Enrolled via DEP: No\nMDM enrollment: No"),
            ["install", "-path", _] => ToolEmulator.Printed(
                "profiles tool no longer supports installs.  Use System Settings Profiles to add configuration profiles.",
                1),
            _ => throw ToolEmulator.NotRecorded("profiles", arguments)
        };
        return Task.FromResult(result);
    }
}
