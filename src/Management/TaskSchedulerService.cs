using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;

namespace ParentalControl.Management;

// The protection of Windows: a service or a startup task, installed by the CLI with elevation.
[SupportedOSPlatform("windows")]
public sealed class TaskSchedulerService : ITaskSchedulerService
{
    public const string TaskName = InstallationPaths.TaskName;
    private const int ErrorCancelled = 1223;

    public static string CliExecutableName => InstallationLayout.Current.CliExecutableName;

    private readonly Func<ProcessStartInfo, CancellationToken, Task<int>> _runProcess;

    public TaskSchedulerService(
        string cliExecutablePath,
        Func<ProcessStartInfo, CancellationToken, Task<int>>? runProcess = null)
    {
        CliExecutablePath = Path.GetFullPath(cliExecutablePath);
        _runProcess = runProcess ?? RunProcessAsync;
    }

    public string CliExecutablePath { get; }

    // The protection runs either as a Windows service or as a startup task; the service is
    // checked first because uninstalling it also removes a leftover startup task.
    public async Task<ProtectionInstallation> GetInstallationAsync(
        CancellationToken cancellationToken = default)
    {
        if (await _runProcess(BuildServiceQueryStartInfo(), cancellationToken) == 0)
        {
            return ProtectionInstallation.Service;
        }
        return await _runProcess(BuildQueryStartInfo(), cancellationToken) == 0
            ? ProtectionInstallation.Task
            : ProtectionInstallation.None;
    }

    // Installation and removal are delegated to the CLI: it deploys the application to the
    // protected Program Files directory before creating the SYSTEM task, configures the
    // local DNS proxy and, on removal, restores the network adapters' DNS settings.
    public async Task InstallAsync(
        CancellationToken cancellationToken = default)
    {
        EnsureCliExists();
        await RunCliAsync("--install-task", cancellationToken);
    }

    public async Task RemoveAsync(
        CancellationToken cancellationToken = default)
    {
        EnsureCliExists();
        var command = await GetInstallationAsync(cancellationToken) == ProtectionInstallation.Service
            ? "--uninstall-service"
            : "--uninstall-task";
        await RunCliAsync(command, cancellationToken);
    }

    public static string BuildQueryArguments(string taskName)
    {
        return $"/Query /TN \"{taskName}\"";
    }

    public static ProcessStartInfo BuildQueryStartInfo()
    {
        return BuildSystemToolStartInfo("schtasks.exe", BuildQueryArguments(TaskName));
    }

    public static ProcessStartInfo BuildServiceQueryStartInfo()
    {
        return BuildSystemToolStartInfo("sc.exe", $"query \"{InstallationPaths.ServiceName}\"");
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

    private static ProcessStartInfo BuildSystemToolStartInfo(string tool, string arguments)
    {
        return new ProcessStartInfo
        {
            FileName = SystemTools.Resolve(tool),
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
    }

    private void EnsureCliExists()
    {
        if (!File.Exists(CliExecutablePath))
        {
            throw new FileNotFoundException(
                $"{CliExecutableName} was not found next to the user interface.",
                CliExecutablePath);
        }
    }

    // Windows returns the exit code of an elevated process, not its output.
    private async Task RunCliAsync(
        string command,
        CancellationToken cancellationToken)
    {
        var exitCode = await _runProcess(
            BuildElevatedCliStartInfo(CliExecutablePath, command),
            cancellationToken);
        if (exitCode == ErrorCancelled)
        {
            throw new AuthenticationCancelledException();
        }
        if (exitCode != 0)
        {
            throw new CliCommandException(command, exitCode, "");
        }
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
