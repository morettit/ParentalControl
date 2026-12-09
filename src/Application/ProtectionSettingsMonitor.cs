using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ParentalControl.Configuration;

namespace ParentalControl.Application;

// Keeps the service settings in sync with appsettings.json without restarting: a save is
// applied after a short debounce, while a missing or invalid file never replaces the last
// valid settings (falling back to the embedded defaults would silently disable categories).
public sealed class ProtectionSettingsMonitor : IOptionsMonitor<ProtectionOptions>, IDisposable
{
    private static readonly TimeSpan DefaultDebounce = TimeSpan.FromSeconds(1);
    private static readonly Action<ILogger, Exception?> ReloadedLog =
        LoggerMessage.Define(
            LogLevel.Information,
            new EventId(1, "SettingsReloaded"),
            "Settings reloaded from appsettings.json.");
    private static readonly Action<ILogger, Exception?> InvalidSettingsLog =
        LoggerMessage.Define(
            LogLevel.Warning,
            new EventId(2, "SettingsInvalid"),
            "appsettings.json is missing or invalid; the previous settings stay active.");
    private static readonly Action<ILogger, Exception?> ListenerFailedLog =
        LoggerMessage.Define(
            LogLevel.Error,
            new EventId(3, "SettingsListenerFailed"),
            "A component could not apply the reloaded settings.");

    private readonly string _directory;
    private readonly string _settingsPath;
    private readonly string[]? _args;
    private readonly ILogger<ProtectionSettingsMonitor> _logger;
    private readonly TimeSpan _debounce;
    private readonly Lock _gate = new();
    private readonly Lock _reloadGate = new();
    private readonly List<Action<ProtectionOptions, string?>> _listeners = [];
    private readonly Timer _reloadTimer;
    private readonly FileSystemWatcher? _watcher;
    private ProtectionOptions _current;
    private string _currentJson;

    // args are the service command-line arguments: like environment variables, they keep
    // overriding the file after every reload.
    public ProtectionSettingsMonitor(
        string directory,
        ILogger<ProtectionSettingsMonitor> logger,
        TimeSpan? debounce = null,
        string[]? args = null)
    {
        _directory = Path.GetFullPath(directory);
        _settingsPath = Path.Combine(_directory, AppConfiguration.SettingsFileName);
        _args = args;
        _logger = logger;
        _debounce = debounce ?? DefaultDebounce;
        _current = AppConfiguration.LoadOptions(_directory, _args);
        _currentJson = JsonSerializer.Serialize(_current);
        _reloadTimer = new Timer(_ => Reload(), null, Timeout.Infinite, Timeout.Infinite);

        if (Directory.Exists(_directory))
        {
            _watcher = new FileSystemWatcher(_directory, AppConfiguration.SettingsFileName)
            {
                NotifyFilter = NotifyFilters.FileName |
                               NotifyFilters.LastWrite |
                               NotifyFilters.Size |
                               NotifyFilters.CreationTime
            };
            _watcher.Changed += OnSettingsFileEvent;
            _watcher.Created += OnSettingsFileEvent;
            _watcher.Renamed += OnSettingsFileEvent;
            _watcher.Error += (_, _) => ScheduleReload();
            _watcher.EnableRaisingEvents = true;
        }
    }

    public ProtectionOptions CurrentValue => Volatile.Read(ref _current);

    public ProtectionOptions Get(string? name)
    {
        return CurrentValue;
    }

    public IDisposable OnChange(Action<ProtectionOptions, string?> listener)
    {
        lock (_gate)
        {
            _listeners.Add(listener);
        }
        return new Subscription(this, listener);
    }

    // Returns true when new settings were published to the listeners.
    public bool Reload()
    {
        // Serialized: a slow read of an older file must never replace newer settings.
        lock (_reloadGate)
        {
            return ReloadCore();
        }
    }

    private bool ReloadCore()
    {
        ProtectionOptions options;
        try
        {
            if (!File.Exists(_settingsPath))
            {
                InvalidSettingsLog(_logger, null);
                return false;
            }
            options = AppConfiguration.LoadOptions(_directory, _args);
        }
        catch (IOException ex)
        {
            // Typically a sharing violation while the file is being replaced: retry shortly.
            InvalidSettingsLog(_logger, ex);
            ScheduleReload();
            return false;
        }
        catch (Exception ex) when (
            ex is InvalidDataException
                or JsonException
                or FormatException
                or InvalidOperationException
                or UnauthorizedAccessException)
        {
            InvalidSettingsLog(_logger, ex);
            return false;
        }

        var json = JsonSerializer.Serialize(options);
        Action<ProtectionOptions, string?>[] listeners;
        lock (_gate)
        {
            if (string.Equals(json, _currentJson, StringComparison.Ordinal))
            {
                return false;
            }
            _currentJson = json;
            Volatile.Write(ref _current, options);
            listeners = _listeners.ToArray();
        }

        ReloadedLog(_logger, null);
        foreach (var listener in listeners)
        {
            try
            {
                listener(options, Options.DefaultName);
            }
            catch (Exception ex)
            {
                // One failing component must not prevent the others from receiving the update.
                ListenerFailedLog(_logger, ex);
            }
        }
        return true;
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _reloadTimer.Dispose();
    }

    private void OnSettingsFileEvent(object sender, FileSystemEventArgs e)
    {
        ScheduleReload();
    }

    private void ScheduleReload()
    {
        try
        {
            _reloadTimer.Change(_debounce, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // The service is stopping.
        }
    }

    private sealed class Subscription(
        ProtectionSettingsMonitor owner,
        Action<ProtectionOptions, string?> listener) : IDisposable
    {
        public void Dispose()
        {
            lock (owner._gate)
            {
                owner._listeners.Remove(listener);
            }
        }
    }
}
