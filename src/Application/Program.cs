using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using ParentalControl.Application;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Tracking;
using ParentalControl.Windows;
using ParentalControl.Management;

if (CliCommandDispatcher.TryResolve(args, out var command))
{
    switch (command)
    {
        case "--install-service":
            return await WindowsRegistration.InstallServiceAsync();
        case "--uninstall-service":
            return await WindowsRegistration.UninstallServiceAsync();
        case "--install-task":
            return await WindowsRegistration.InstallTaskAsync();
        case "--uninstall-task":
            return await WindowsRegistration.UninstallTaskAsync();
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
        case "--help":
            await PrintHelpAsync();
            return 0;
    }
}

var builder = Host.CreateApplicationBuilder(args);
var embeddedAppSettings = typeof(Program).Assembly
    .GetManifestResourceStream("ParentalControl.appsettings.json");
if (embeddedAppSettings is not null)
{
    builder.Configuration.AddJsonStream(embeddedAppSettings);
}
builder.Services.Configure<ProtectionOptions>(
    builder.Configuration.GetSection(ProtectionOptions.SectionName));
builder.Services.AddSingleton<HostsBlocker>();
builder.Services.AddSingleton<CategoryListDownloader>();
builder.Services.AddSingleton<TrackingWorker>();
builder.Services.AddHostedService(provider =>
    provider.GetRequiredService<TrackingWorker>());
builder.Services.AddHostedService<ProtectionWorker>();
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = WindowsRegistration.ServiceName;
});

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
          ParentalControl.exe --install-service Install as an automatic Windows service (Admin)
          ParentalControl.exe --uninstall-service
          ParentalControl.exe --install-task    Install as a task launched at Windows startup (Admin)
          ParentalControl.exe --uninstall-task

        Edit appsettings.json in the application directory to change blocked domains.
        """);
}
