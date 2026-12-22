using ParentalControl.Management;

namespace ParentalControl.Tests.Emulators;

// A system tool emulated from the transcripts of the labs. It answers only the uses the labs
// recorded: any other use is refused, so a test cannot rely on an answer nobody observed.
internal interface IToolEmulator : ICommandRunner
{
    // The absolute path the adapters start the tool with.
    string FileName { get; }

    bool Supports(IReadOnlyList<string> arguments);

    // The arguments of a format 1 transcript line, where they were joined with spaces.
    IReadOnlyList<string> SplitRecorded(string arguments);
}

internal static class ToolEmulator
{
    // Refuses a use that the labs did not record.
    public static NotSupportedException NotRecorded(string tool, IReadOnlyList<string> arguments)
    {
        return new NotSupportedException(
            $"The labs did not record {tool} {string.Join(' ', arguments)}: record it before emulating it.");
    }

    // Tools end what they print with a line break.
    public static CommandResult Printed(string output, int exitCode = 0)
    {
        return new CommandResult(exitCode, output.Length == 0 ? "" : output + "\n", "");
    }

    public static CommandResult Failed(string errors, int exitCode)
    {
        return new CommandResult(exitCode, "", errors + "\n");
    }
}
