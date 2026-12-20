namespace ParentalControl.Management;

public sealed record CommandResult(int ExitCode, string StandardOutput, string StandardError);

// Runs a system tool. SystemCommandRunner starts a real process; the tests use emulators that answer
// as the tools did on the machines where the transcripts were recorded.
public interface ICommandRunner
{
    Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default);
}

public sealed class SystemCommandRunner : ICommandRunner
{
    public static SystemCommandRunner Instance { get; } = new();

    public Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        return ProcessRunner.ExecuteAsync(fileName, arguments, cancellationToken);
    }
}