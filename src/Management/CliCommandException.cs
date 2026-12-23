namespace ParentalControl.Management;

// The administrator closed the authentication window, or declined the elevation that Windows
// asks for: nothing changed.
public sealed class AuthenticationCancelledException()
    : OperationCanceledException("The authentication of an administrator was cancelled.");

// The CLI ended with an error. Output is what it wrote, in English, and is empty when the system
// does not return it, as for a command that Windows elevates: the interfaces show a message in the
// language of the user, and this text only on request.
public sealed class CliCommandException(string command, int exitCode, string output)
    : IOException(Describe(command, exitCode, output))
{
    public string Command { get; } = command;

    public int ExitCode { get; } = exitCode;

    public string Output { get; } = output.Trim();

    // Both streams, as they explain the failure together; once when osascript has already joined them.
    public static CliCommandException From(string command, CommandResult result)
    {
        var printed = result.StandardOutput.Trim();
        var errors = result.StandardError.Trim();
        var output = errors.Length == 0 || errors == printed
            ? printed
            : printed.Length == 0 ? errors : $"{printed}\n{errors}";
        return new CliCommandException(command, result.ExitCode, output);
    }

    private static string Describe(string command, int exitCode, string output)
    {
        var text = output.Trim();
        return text.Length > 0 ? text : $"{command} exited with code {exitCode}.";
    }
}
