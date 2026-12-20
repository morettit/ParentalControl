using System.Runtime.Versioning;
using System.Text;
using ParentalControl.Management;

namespace ParentalControl.Windows;

// Runs a Windows tool with a whole command line: sc.exe, schtasks.exe and netsh parse their own
// quoting, so their arguments are never split. The tests record the command lines instead.
public interface IWindowsCommandLine
{
    // The output; InvalidOperationException when the tool fails.
    Task<string> RunAsync(string tool, string arguments);

    // For a resource that may already be absent: a failure is ignored.
    Task TryRunAsync(string tool, string arguments);

    Task<int> ExitCodeAsync(string tool, string arguments, CancellationToken cancellationToken = default);
}

[SupportedOSPlatform("windows")]
public sealed class WindowsCommandLine : IWindowsCommandLine
{
    public static WindowsCommandLine Instance { get; } = new();

    public Task<string> RunAsync(string tool, string arguments)
    {
        return ProcessRunner.RunAsync(tool, arguments);
    }

    public Task TryRunAsync(string tool, string arguments)
    {
        return ProcessRunner.TryRunAsync(tool, arguments);
    }

    public async Task<int> ExitCodeAsync(string tool, string arguments, CancellationToken cancellationToken = default)
    {
        return (await ProcessRunner.ExecuteAsync(tool, arguments, cancellationToken)).ExitCode;
    }

    // A script for Windows PowerShell, encoded so that no quoting of the command line can change it.
    public static string PowerShellArguments(string script)
    {
        return "-NoProfile -NonInteractive -EncodedCommand " +
               Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
    }
}
