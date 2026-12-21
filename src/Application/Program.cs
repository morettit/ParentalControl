using Microsoft.Extensions.Hosting;
using ParentalControl.Application;
using ParentalControl.Linux;
using ParentalControl.MacOS;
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
        // Linux and macOS have only the service: the task commands do the same.
        var install = command is "--install-service" or "--install-task";
        if (OperatingSystem.IsLinux())
        {
            return install
                ? await LinuxRegistration.InstallServiceAsync()
                : await LinuxRegistration.UninstallServiceAsync();
        }
        if (OperatingSystem.IsMacOS())
        {
            return install
                ? await MacRegistration.InstallServiceAsync()
                : await MacRegistration.UninstallServiceAsync();
        }

        await Console.Error.WriteLineAsync(
            "Installing the protection is not available on this system.");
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
            return await WhileStoppedAsync(() => ProtectionRunner.RepairDatabaseAsync());
        case "--reset-db":
            var confirmed = CliCommandDispatcher.HasResetConfirmation(args);
            return confirmed
                ? await WhileStoppedAsync(() => ProtectionRunner.ResetDatabaseAsync(confirmed))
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

// On Linux and macOS a running protection does not lock its database as on Windows: a change of
// the database waits for it to stop.
static Task<int> WhileStoppedAsync(Func<Task<int>> operation)
{
    if (OperatingSystem.IsLinux())
    {
        return LinuxRegistration.WhileStoppedAsync(operation);
    }
    return OperatingSystem.IsMacOS() ? MacRegistration.WhileStoppedAsync(operation) : operation();
}
