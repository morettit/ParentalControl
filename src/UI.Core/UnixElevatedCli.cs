using System.Globalization;
using System.Text.RegularExpressions;
using ParentalControl.Management;

namespace ParentalControl.UI;

// Starts the CLI next to the interface as root once an administrator has authenticated: pkexec
// shows the polkit dialog of the desktop on Linux (M13), osascript the authentication window of
// macOS (M18). The interface itself never runs as root.
public sealed partial class UnixElevatedCli : IElevatedCli
{
    public const string Pkexec = "/usr/bin/pkexec";
    public const string Osascript = "/usr/bin/osascript";

    // pkexec exits with 126 when the dialog is dismissed and with 127 when the authentication
    // fails or no polkit agent can ask for it.
    private const int PkexecDismissed = 126;
    private const int PkexecNotAuthorized = 127;

    // The AppleScript error of a cancelled authentication window.
    private const int UserCanceled = -128;

    private readonly ICommandRunner _commands;
    private readonly bool _macOS;

    public UnixElevatedCli(string cliExecutablePath, ICommandRunner commands, bool macOS)
    {
        CliExecutablePath = Path.GetFullPath(cliExecutablePath);
        _commands = commands;
        _macOS = macOS;
    }

    public string CliExecutablePath { get; }

    public async Task<CommandResult?> RunAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(CliExecutablePath))
        {
            throw new FileNotFoundException(
                $"{Path.GetFileName(CliExecutablePath)} was not found next to the user interface.",
                CliExecutablePath);
        }

        if (_macOS)
        {
            var script = BuildAppleScript(CliExecutablePath, arguments);
            return ReadOsascriptResult(await _commands.RunAsync(Osascript, ["-e", script], cancellationToken));
        }

        var result = await _commands.RunAsync(Pkexec, [CliExecutablePath, .. arguments], cancellationToken);
        return result.ExitCode is PkexecDismissed or PkexecNotAuthorized ? null : result;
    }

    // "do shell script" returns only the output of a command that succeeds, and turns the line
    // endings into those of classic Mac OS unless told not to. The command therefore writes its
    // errors among its output and ends with its exit code on a line of its own. Every word reaches
    // the shell as an AppleScript string quoted for it by "quoted form of", so a path with spaces
    // or quotes stays one argument.
    public static string BuildAppleScript(string cliExecutablePath, IReadOnlyList<string> arguments)
    {
        var words = new[] { cliExecutablePath }
            .Concat(arguments)
            .Select(word => $"(quoted form of \"{EscapeAppleScript(word)}\")");
        return "do shell script " + string.Join(" & \" \" & ", words) +
               " & \" 2>&1; printf '\\\\n%s' \\\"$?\\\"\"" +
               " with administrator privileges without altering line endings";
    }

    // The output of the command and its exit code, or null when the window was cancelled. Any
    // other error of osascript is returned as it is, with its own exit code.
    public static CommandResult? ReadOsascriptResult(CommandResult result)
    {
        if (result.ExitCode != 0)
        {
            var error = ExecutionErrorRegex().Match(result.StandardError);
            return error.Success &&
                   int.Parse(error.Groups["code"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) == UserCanceled
                ? null
                : result;
        }

        // osascript ends the result of the script with a line feed of its own.
        var output = result.StandardOutput.EndsWith('\n') ? result.StandardOutput[..^1] : result.StandardOutput;
        var separator = output.LastIndexOf('\n');
        if (separator < 0 ||
            !int.TryParse(output[(separator + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var exitCode))
        {
            return result;
        }

        var printed = output[..separator];
        return new CommandResult(exitCode, printed, exitCode == 0 ? "" : printed);
    }

    private static string EscapeAppleScript(string value)
    {
        return value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\((?<code>-?\d+)\)\s*$", RegexOptions.None, 1000)]
    private static partial Regex ExecutionErrorRegex();
}
