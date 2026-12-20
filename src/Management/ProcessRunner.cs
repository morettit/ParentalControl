using System.Diagnostics;

namespace ParentalControl.Management;

// Runs the system tools. Windows command lines are built whole, because sc.exe and netsh parse
// their own quoting; the tools of Linux and macOS receive each argument on its own, so names with
// spaces or quotes, such as the network services of macOS, need no escaping.
public static class ProcessRunner
{
    public static async Task TryRunAsync(string fileName, string arguments)
    {
        try
        {
            await RunAsync(fileName, arguments);
        }
        catch (InvalidOperationException)
        {
            // The resource may already be absent.
        }
    }

    public static async Task<string> RunAsync(string fileName, string arguments)
    {
        var startInfo = CreateStartInfo(fileName);
        startInfo.Arguments = arguments;
        return EnsureSuccess(fileName, await RunAsync(startInfo, CancellationToken.None));
    }

    // The exit code and both outputs of a whole Windows command line, whatever the exit code.
    public static Task<CommandResult> ExecuteAsync(
        string fileName,
        string arguments,
        CancellationToken cancellationToken = default)
    {
        var startInfo = CreateStartInfo(fileName);
        startInfo.Arguments = arguments;
        return RunAsync(startInfo, cancellationToken);
    }

    public static async Task TryRunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await RunAsync(fileName, arguments, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            // The resource may already be absent.
        }
    }

    public static async Task<string> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        return EnsureSuccess(fileName, await ExecuteAsync(fileName, arguments, cancellationToken));
    }

    // The exit code and both outputs, whatever the exit code.
    public static Task<CommandResult> ExecuteAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        var startInfo = CreateStartInfo(fileName);
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }
        return RunAsync(startInfo, cancellationToken);
    }

    private static ProcessStartInfo CreateStartInfo(string fileName)
    {
        return new ProcessStartInfo
        {
            FileName = SystemTools.Resolve(fileName),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
    }

    private static async Task<CommandResult> RunAsync(
        ProcessStartInfo startInfo,
        CancellationToken cancellationToken)
    {
        using var process = new Process { StartInfo = startInfo };
        process.Start();

        // Both pipes are drained concurrently: reading them one after the other can deadlock
        // when the child fills the buffer of the pipe that is not being read.
        var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
        await Task.WhenAll(stdout, stderr);
        await process.WaitForExitAsync(cancellationToken);
        return new CommandResult(process.ExitCode, await stdout, await stderr);
    }

    private static string EnsureSuccess(string fileName, CommandResult result)
    {
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"{fileName} exited with code {result.ExitCode}: {result.StandardError.Trim()}");
        }

        return result.StandardOutput;
    }
}