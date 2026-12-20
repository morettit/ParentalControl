using Microsoft.Extensions.Hosting;
using ParentalControl.Application;
using ParentalControl.Management;
using ParentalControl.Windows;

if (CliCommandDispatcher.TryResolve(args, out var command))
{
    if (CliCommandDispatcher.IsInstallationCommand(command))
    {
        if (!OperatingSystem.IsWindows())
        {
            await Console.Error.WriteLineAsync(
                "Installing the protection is not available on this system yet.");
            return 1;
        }

        return command switch
        {
            "--install-service" => await WindowsRegistration.InstallServiceAsync(),
            "--uninstall-service" => await WindowsRegistration.UninstallServiceAsync(),
            "--install-task" => await WindowsRegistration.InstallTaskAsync(),
            _ => await WindowsRegistration.UninstallTaskAsync()
        };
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
            return await ProtectionRunner.RepairDatabaseAsync();
        case "--reset-db":
            return await ProtectionRunner.ResetDatabaseAsync(
                CliCommandDispatcher.HasResetConfirmation(args));
        case "--save-settings":
            return await SettingsCommand.SaveAsync(args);
        case "--help":
            await PrintHelpAsync();
            return 0;
    }
}

var builder = AppConfiguration.CreateHostBuilder(
    args,
    InstallationPaths.ResolveSettingsDirectory(AppContext.BaseDirectory));
await builder.Build().RunAsync();
return 0;

static async Task PrintHelpAsync()
{
    await Console.Out.WriteLineAsync("""
        ParentalControl

        Usage:
          ParentalControl.exe --run              Run interactively or as a Windows service
          ParentalControl.exe --block-now       Apply the configured blocks once
          ParentalControl.exe --unblock-now     Remove rules and hosts entries created by this app
          ParentalControl.exe --status           Show protection and database status
          ParentalControl.exe --integrity-check  Verify tracking SQLite integrity
          ParentalControl.exe --backup-db        Create a tracking SQLite backup
          ParentalControl.exe --repair-db        Repair tracking SQLite or restore its backup
          ParentalControl.exe --reset-db --yes   Recreate tracking SQLite
          ParentalControl.exe --save-settings <file> --expected-sha256 <hash>
                                                 Replace the settings with a checked file (Admin)
          ParentalControl.exe --install-service Install as an automatic Windows service (Admin)
          ParentalControl.exe --uninstall-service
          ParentalControl.exe --install-task    Install as a task launched at Windows startup (Admin)
          ParentalControl.exe --uninstall-task

        Edit appsettings.json in the application directory (C:\Program Files\ParentalControl
        once installed) to change blocked domains: the running protection applies saved
        changes within a few seconds.
        """);
}
