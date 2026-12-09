using System.ComponentModel;
using System.Diagnostics;

namespace ParentalControl.Management;

public sealed class TaskSchedulerService : ITaskSchedulerService
{
    public const string TaskName = "ParentalControl Startup";
    public const string CliExecutableName = "ParentalControl.exe";
    private const int ErrorCancelled = 1223;

    private readonly Func<ProcessStartInfo, CancellationToken, Task<int>> _runProcess;

    public TaskSchedulerService(
        string cliExecutablePath,
        Func<ProcessStartInfo, CancellationToken, Task<int>>? runProcess = null)
    {
        CliExecutablePath = Path.GetFullPath(cliExecutablePath);
        _runProcess = runProcess ?? RunProcessAsync;
    }

    public string CliExecutablePath { get; }

    public async Task<bool> IsInstalledAsync(
        CancellationToken cancellationToken = default)
    {
        return await _runProcess(BuildQueryStartInfo(), cancellationToken) == 0;
    }

    // Installation and removal are delegated to the CLI: it deploys the application to the
    // protected Program Files directory before creating the SYSTEM task, configures the
    // local DNS proxy and, on removal, restores the network adapters' DNS settings.
    public Task<bool> InstallAsync(
        CancellationToken cancellationToken = default)
    {
        return RunCliAsync("--install-task", cancellationToken);
    }

    public Task<bool> RemoveAsync(
        CancellationToken cancellationToken = default)
    {
        return RunCliAsync("--uninstall-task", cancellationToken);
    }

    public static string BuildQueryArguments(string taskName)
    {
        return $"/Query /TN \"{taskName}\"";
    }

    public static ProcessStartInfo BuildQueryStartInfo()
    {
        return new ProcessStartInfo
        {
            FileName = SystemTools.Resolve("schtasks.exe"),
            Arguments = BuildQueryArguments(TaskName),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
    }

    public static ProcessStartInfo BuildElevatedCliStartInfo(
        string cliExecutablePath,
        string command)
    {
        return new ProcessStartInfo
        {
            FileName = cliExecutablePath,
            Arguments = command,
            WorkingDirectory = Path.GetDirectoryName(cliExecutablePath) ?? "",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
    }

    private async Task<bool> RunCliAsync(
        string command,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(CliExecutablePath))
        {
            throw new FileNotFoundException(
                $"{CliExecutableName} was not found next to the user interface.",
                CliExecutablePath);
        }

        var exitCode = await _runProcess(
            BuildElevatedCliStartInfo(CliExecutablePath, command),
            cancellationToken);
        return exitCode == 0;
    }

    private static async Task<int> RunProcessAsync(
        ProcessStartInfo startInfo,
        CancellationToken cancellationToken)
    {
        try
        {
            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException(
                    $"Could not start {startInfo.FileName}.");
            if (startInfo.RedirectStandardOutput)
            {
                await Task.WhenAll(
                    process.StandardOutput.ReadToEndAsync(cancellationToken),
                    process.StandardError.ReadToEndAsync(cancellationToken));
            }
            await process.WaitForExitAsync(cancellationToken);
            return process.ExitCode;
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == ErrorCancelled)
        {
            // The user declined the UAC elevation prompt.
            return ErrorCancelled;
        }
    }
}
