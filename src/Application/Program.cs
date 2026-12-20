using Microsoft.Extensions.Hosting;
using ParentalControl.Application;
using ParentalControl.Linux;
using ParentalControl.Management;
using ParentalControl.Windows;

if (CliCommandDispatcher.TryResolve(args, out var command))
{
    if (CliCommandDispatcher.IsInstallationCommand(command))
    {
        if (OperatingSystem.IsWindows())
        {
            return command switch
            {
                "--install-service" => await WindowsRegistration.InstallServiceAsync(),
                "--uninstall-service" => await WindowsRegistration.UninstallServiceAsync(),
                "--install-task" => await WindowsRegistration.InstallTaskAsync(),
                _ => await WindowsRegistration.UninstallTaskAsync()
            };
        }
        if (OperatingSystem.IsLinux())
        {
            // Linux has only the systemd unit: the task commands do the same.
            return command is "--install-service" or "--install-task"
                ? await LinuxRegistration.InstallServiceAsync()
                : await LinuxRegistration.UninstallServiceAsync();
        }

        await Console.Error.WriteLineAsync(
            "Installing the protection is not available on this system yet.");
        return 1;
    }

    switch (command)
    {
        case "--block-now":
            return await ProtectionRunner.ApplyNowAsync();
        case "--unblock-now":
            return await ProtectionRunner.RemoveNowAsync();
        case "--status":
            return await ProtectionRunner.StatusAsync();
        case "--integrity-check":
            return await ProtectionRunner.IntegrityCheckAsync();
        case "--backup-db":
            return await ProtectionRunner.BackupDatabaseAsync();
        case "--repair-db":
            return OperatingSystem.IsLinux()
                ? await LinuxRegistration.WhileStoppedAsync(() => ProtectionRunner.RepairDatabaseAsync())
                : await ProtectionRunner.RepairDatabaseAsync();
        case "--reset-db":
            var confirmed = CliCommandDispatcher.HasResetConfirmation(args);
            return OperatingSystem.IsLinux() && confirmed
                ? await LinuxRegistration.WhileStoppedAsync(() => ProtectionRunner.ResetDatabaseAsync(confirmed))
                : await ProtectionRunner.ResetDatabaseAsync(confirmed);
        case "--save-settings":
            return await SettingsCommand.SaveAsync(args);
        case "--help":
            await Console.Out.WriteLineAsync(CliHelp.ForCurrentOS());
            return 0;
    }
}

var builder = AppConfiguration.CreateHostBuilder(
    args,
    InstallationPaths.ResolveSettingsDirectory(AppContext.BaseDirectory));
await builder.Build().RunAsync();
return 0;
