using System.IO;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.UI.WPF;

namespace ParentalControl.Tests;

public sealed class ManagementCoverageTests
{
    [Fact]
    public async Task MaintenanceService_BackupAndIntegrity()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString("N"));
        var options = new TrackingOptions
        {
            DatabasePath = Path.Combine(directory, "tracking.db"),
            BackupDirectory = Path.Combine(directory, "backups"),
            BackupCount = 2
        };
        var maintenance = new TrackingMaintenanceService(options);

        Assert.True(await maintenance.IntegrityCheckAsync());
        var backup = await maintenance.BackupAsync();
        Assert.True(File.Exists(backup));

        await maintenance.ResetAsync();
        Assert.True(await maintenance.IntegrityCheckAsync());
    }

    [Fact]
    public void RelayCommand_ExecuteInvokesAsyncAction()
    {
        var completed = false;
        var command = new RelayCommand(async () =>
        {
            completed = true;
            await Task.CompletedTask;
        });

        command.Execute(null);

        Assert.True(command.CanExecute(null));
        Assert.True(completed);
    }
}
