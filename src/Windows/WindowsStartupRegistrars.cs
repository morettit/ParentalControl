using System.Runtime.Versioning;
using ParentalControl.Management;
using ParentalControl.Platform;

namespace ParentalControl.Windows;

// The protection of Windows starts with the computer as an automatic service or, for older
// installations, as a startup task of SYSTEM. Either way it may find the other one left behind.
[SupportedOSPlatform("windows")]
public abstract class WindowsStartupRegistrar(IWindowsCommandLine commands) : IServiceRegistrar
{
    protected const string ServiceName = InstallationPaths.ServiceName;
    protected const string TaskName = InstallationPaths.TaskName;

    protected IWindowsCommandLine Commands { get; } = commands;

    // The service is checked first: removing it also removes a startup task left behind.
    public async Task<ProtectionInstallation> GetInstallationAsync(CancellationToken cancellationToken = default)
    {
        if (await Commands.ExitCodeAsync("sc.exe", $"query \"{ServiceName}\"", cancellationToken) == 0)
        {
            return ProtectionInstallation.Service;
        }
        return await Commands.ExitCodeAsync(
                "schtasks.exe",
                TaskSchedulerService.BuildQueryArguments(TaskName),
                cancellationToken) == 0
            ? ProtectionInstallation.Task
            : ProtectionInstallation.None;
    }

    public abstract Task RegisterAsync(string executable, CancellationToken cancellationToken = default);

    public abstract Task StartAsync(CancellationToken cancellationToken = default);

    public abstract Task UninstallAsync(CancellationToken cancellationToken = default);

    protected async Task RemoveTaskAsync()
    {
        await Commands.TryRunAsync("schtasks.exe", $"/End /TN \"{TaskName}\"");
        await Commands.TryRunAsync("schtasks.exe", $"/Delete /TN \"{TaskName}\" /F");
    }
}

// An automatic service, restarted after a failure.
[SupportedOSPlatform("windows")]
public sealed class WindowsServiceRegistrar(IWindowsCommandLine commands) : WindowsStartupRegistrar(commands)
{
    public WindowsServiceRegistrar() : this(WindowsCommandLine.Instance)
    {
    }

    public override async Task RegisterAsync(string executable, CancellationToken cancellationToken = default)
    {
        await Commands.RunAsync("sc.exe", WindowsRegistration.BuildServiceCreateArguments(executable));
        await Commands.RunAsync("sc.exe", WindowsRegistration.BuildServiceDescriptionArguments());
        await Commands.RunAsync("sc.exe", WindowsRegistration.BuildServiceConfigArguments());
        await Commands.RunAsync("sc.exe", WindowsRegistration.BuildServiceFailureArguments());
    }

    public override async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await Commands.RunAsync("sc.exe", $"start \"{ServiceName}\"");
    }

    public override async Task UninstallAsync(CancellationToken cancellationToken = default)
    {
        await Commands.TryRunAsync("sc.exe", $"stop \"{ServiceName}\"");
        await Commands.TryRunAsync("sc.exe", $"delete \"{ServiceName}\"");
        await RemoveTaskAsync();
    }
}

// A task of SYSTEM that starts with Windows: the installation of the first versions.
[SupportedOSPlatform("windows")]
public sealed class WindowsStartupTaskRegistrar(IWindowsCommandLine commands) : WindowsStartupRegistrar(commands)
{
    public WindowsStartupTaskRegistrar() : this(WindowsCommandLine.Instance)
    {
    }

    public override async Task RegisterAsync(string executable, CancellationToken cancellationToken = default)
    {
        await Commands.RunAsync("schtasks.exe", WindowsRegistration.BuildTaskCreateArguments(executable));
    }

    // The task starts by itself at the next startup when Windows refuses to run it now.
    public override async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await Commands.TryRunAsync("schtasks.exe", $"/Run /TN \"{TaskName}\"");
    }

    public override Task UninstallAsync(CancellationToken cancellationToken = default)
    {
        return RemoveTaskAsync();
    }
}
