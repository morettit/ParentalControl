using System.Diagnostics;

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
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = startInfo };
        process.Start();

        var stdout = await process.StandardOutput.ReadToEndAsync();
        var stderr = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"{fileName} exited with code {process.ExitCode}: {stderr.Trim()}");
        }

        return stdout;
    }
}
