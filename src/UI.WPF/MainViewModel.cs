using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using Microsoft.Extensions.Configuration;
using ParentalControl.Configuration;
using ParentalControl.Management;

namespace ParentalControl.UI.WPF;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly TrackingMaintenanceService _maintenance;
    private readonly TaskSchedulerService _taskScheduler;
    private string _statusText = "Ready";

    public event PropertyChangedEventHandler? PropertyChanged;

    public MainViewModel()
    {
        var options = LoadOptions();
        _maintenance = new TrackingMaintenanceService(options.Tracking);
        var cliExecutable = Path.Combine(
            AppContext.BaseDirectory,
            "ParentalControl.exe");
        _taskScheduler = new TaskSchedulerService(
            File.Exists(cliExecutable)
                ? cliExecutable
                : Environment.ProcessPath);

        RefreshStatusCommand = new RelayCommand(RefreshStatusAsync);
        IntegrityCommand = new RelayCommand(IntegrityAsync);
        BackupCommand = new RelayCommand(BackupAsync);
        RepairCommand = new RelayCommand(RepairAsync);
        ResetCommand = new RelayCommand(ResetAsync);
        InstallTaskCommand = new RelayCommand(InstallTaskAsync);
        RemoveTaskCommand = new RelayCommand(RemoveTaskAsync);
    }

    public string StatusText
    {
        get => _statusText;
        private set
        {
            _statusText = value;
            PropertyChanged?.Invoke(this,
                new PropertyChangedEventArgs(nameof(StatusText)));
        }
    }

    public ICommand RefreshStatusCommand { get; }
    public ICommand IntegrityCommand { get; }
    public ICommand BackupCommand { get; }
    public ICommand RepairCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand InstallTaskCommand { get; }
    public ICommand RemoveTaskCommand { get; }

    public void SetStatusText(string text)
    {
        StatusText = text;
    }

    private async Task RefreshStatusAsync()
    {
        var installed = await _taskScheduler.IsInstalledAsync();
        var options = LoadOptions();
        StatusText = JsonSerializer.Serialize(new
        {
            TaskInstalled = installed,
            TrackingEnabled = options.Tracking.Enabled,
            DatabaseExists = File.Exists(
                Path.GetFullPath(options.Tracking.DatabasePath)),
            DatabasePath = Path.GetFullPath(
                options.Tracking.DatabasePath)
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    private async Task IntegrityAsync()
    {
        var valid = await _maintenance.IntegrityCheckAsync();
        StatusText = valid
            ? "Database integrity: OK"
            : "Database integrity: INVALID";
    }

    private async Task BackupAsync()
    {
        var path = await _maintenance.BackupAsync();
        StatusText = $"Backup created:\n{path}";
    }

    private async Task RepairAsync()
    {
        var repaired = await _maintenance.RepairAsync();
        StatusText = repaired
            ? "Database repaired: OK"
            : "Database repair: FAILED";
    }

    private async Task ResetAsync()
    {
        var confirmed = MessageBox.Show(
            "Reset the tracking database?",
            "ParentalControl",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirmed != MessageBoxResult.Yes)
        {
            return;
        }

        await _maintenance.ResetAsync();
        StatusText = "Database reset: OK";
    }

    private async Task InstallTaskAsync()
    {
        var installed = await _taskScheduler.InstallAsync();
        StatusText = installed
            ? "Scheduled task installed: OK"
            : "Scheduled task installation: FAILED";
    }

    private async Task RemoveTaskAsync()
    {
        var removed = await _taskScheduler.RemoveAsync();
        StatusText = removed
            ? "Scheduled task removed: OK"
            : "Scheduled task removal: FAILED";
    }

    private static ProtectionOptions LoadOptions()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "appsettings.json");
        var builder = new ConfigurationBuilder();
        if (File.Exists(path))
        {
            builder.SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: false);
        }
        return builder.Build()
            .GetSection(ProtectionOptions.SectionName)
            .Get<ProtectionOptions>()
            ?? new ProtectionOptions();
    }
}

public sealed class RelayCommand(Func<Task> execute) : ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter)
    {
        _ = execute();
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
