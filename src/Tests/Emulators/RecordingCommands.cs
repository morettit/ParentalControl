using ParentalControl.Management;

namespace ParentalControl.Tests.Emulators;

// Records the commands it receives, as "tool argument argument", and answers each with the
// result the test chose, by default a success without output.
internal sealed class RecordingCommands : ICommandRunner
{
    private readonly Dictionary<string, CommandResult> _results = new(StringComparer.Ordinal);

    public List<string> Calls { get; } = [];

    public RecordingCommands Returning(string command, CommandResult result)
    {
        _results[command] = result;
        return this;
    }

    public Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        var command = string.Join(' ', [fileName, .. arguments]);
        Calls.Add(command);
        return Task.FromResult(_results.GetValueOrDefault(command) ?? new CommandResult(0, "", ""));
    }
}