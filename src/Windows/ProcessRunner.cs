using System.Diagnostics;
using ParentalControl.Management;

namespace ParentalControl.Windows;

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
        var startInfo = new ProcessStartInfo
        {
            FileName = SystemTools.Resolve(fileName),
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = startInfo };
        process.Start();

        // Both pipes are drained concurrently: reading them one after the other can deadlock
        // when the child fills the buffer of the pipe that is not being read.
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await Task.WhenAll(stdout, stderr);
        await process.WaitForExitAsync();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"{fileName} exited with code {process.ExitCode}: {(await stderr).Trim()}");
        }

        return await stdout;
    }
}
