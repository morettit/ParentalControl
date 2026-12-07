using System.Diagnostics;

namespace ParentalControl.Management;

public sealed class TaskSchedulerService : ITaskSchedulerService
{
    public const string TaskName = "ParentalControl Startup";
    private readonly string _executablePath;

    public TaskSchedulerService(string? executablePath = null)
    {
        _executablePath = executablePath
            ?? Environment.ProcessPath
            ?? throw new InvalidOperationException(
                "Cannot determine executable path.");
    }

    public async Task<bool> IsInstalledAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(
            "schtasks.exe",
            $"/Query /TN \"{TaskName}\"",
            cancellationToken);
        return result.ExitCode == 0;
    }

    public async Task<bool> InstallAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(
            "schtasks.exe",
            $"/Create /TN \"{TaskName}\" /SC ONSTART /RU SYSTEM /RL HIGHEST " +
            $"/TR \"\\\"{_executablePath}\\\" --run\" /F",
            cancellationToken);
        return result.ExitCode == 0;
    }

    public async Task<bool> RemoveAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(
            "schtasks.exe",
            $"/Delete /TN \"{TaskName}\" /F",
            cancellationToken);
        return result.ExitCode == 0;
    }

    private static async Task<(int ExitCode, string Output)> RunAsync(
        string fileName,
        string arguments,
        CancellationToken cancellationToken)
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
        var stdout = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = await process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return (process.ExitCode, stdout + stderr);
    }
}
