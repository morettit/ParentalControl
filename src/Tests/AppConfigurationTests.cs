using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ParentalControl.Application;
using ParentalControl.Configuration;
using ParentalControl.Tracking;

namespace ParentalControl.Tests;

public sealed class AppConfigurationTests
{
    private const string UserSettings = """
        {
          "ParentalControl": {
            "RefreshIntervalMinutes": 15,
            "CategoryLists": { "adult": { "Enabled": true } },
            "Tracking": { "UpstreamDns": "9.9.9.9" }
          }
        }
        """;

    [Fact]
    public void ServiceConfiguration_FileOverridesTheEmbeddedDefaults()
    {
        using var directory = new TemporaryDirectory();
        File.WriteAllText(directory.Combine(AppConfiguration.SettingsFileName), UserSettings);

        using var host = AppConfiguration.CreateHostBuilder(
            ["--ParentalControl:Tracking:FlushIntervalSeconds=12"],
            directory.Path).Build();
        var options = host.Services
            .GetRequiredService<IOptionsMonitor<ProtectionOptions>>()
            .CurrentValue;

        Assert.Equal(15, options.RefreshIntervalMinutes);
        Assert.True(options.CategoryLists["adult"].Enabled);
        Assert.Equal("9.9.9.9", options.Tracking.UpstreamDns);
        Assert.NotEmpty(options.CategoryLists["adult"].Urls);
        Assert.False(options.CategoryLists["gambling"].Enabled);
        // As for the service host, command-line arguments keep overriding the file.
        Assert.Equal(12, options.Tracking.FlushIntervalSeconds);
    }

    [Fact]
    public async Task SettingsMonitor_PublishesAnAtomicallySavedFile()
    {
        using var directory = new TemporaryDirectory();
        var settingsPath = directory.Combine(AppConfiguration.SettingsFileName);
        File.WriteAllText(settingsPath, UserSettings);
        using var monitor = new ProtectionSettingsMonitor(
            directory.Path,
            NullLogger<ProtectionSettingsMonitor>.Instance,
            debounce: TimeSpan.FromMilliseconds(100));
        var published = new TaskCompletionSource<ProtectionOptions>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = monitor.OnChange((options, _) => published.TrySetResult(options));

        // Same sequence as the UI: a temporary file atomically replaces the settings.
        File.WriteAllText(settingsPath + ".tmp", WithRefreshInterval(30));
        File.Move(settingsPath + ".tmp", settingsPath, overwrite: true);

        var reloaded = await published.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(30, reloaded.RefreshIntervalMinutes);
        Assert.Same(reloaded, monitor.CurrentValue);
    }

    [Fact]
    public void SettingsMonitor_KeepsTheLastValidSettings()
    {
        using var directory = new TemporaryDirectory();
        var settingsPath = directory.Combine(AppConfiguration.SettingsFileName);
        File.WriteAllText(settingsPath, UserSettings);
        using var monitor = CreateManualMonitor(directory);
        var notifications = 0;
        using var subscription = monitor.OnChange((_, _) => notifications++);

        File.WriteAllText(settingsPath, "{ \"ParentalControl\": ");
        Assert.False(monitor.Reload());
        File.WriteAllText(settingsPath, """{ "ParentalControl": { "RefreshIntervalMinutes": "often" } }""");
        Assert.False(monitor.Reload());
        File.Delete(settingsPath);
        Assert.False(monitor.Reload());
        File.WriteAllText(settingsPath, UserSettings);
        Assert.False(monitor.Reload());

        Assert.Equal(0, notifications);
        Assert.Equal(15, monitor.CurrentValue.RefreshIntervalMinutes);
        Assert.True(monitor.CurrentValue.CategoryLists["adult"].Enabled);
    }

    [Fact]
    public void SettingsMonitor_IsolatesFailingListeners()
    {
        using var directory = new TemporaryDirectory();
        var settingsPath = directory.Combine(AppConfiguration.SettingsFileName);
        File.WriteAllText(settingsPath, UserSettings);
        using var monitor = CreateManualMonitor(directory);
        var received = new List<int>();
        using var failing = monitor.OnChange((_, _) => throw new InvalidOperationException("listener"));
        var removed = monitor.OnChange((_, _) => received.Add(-1));
        using var recording = monitor.OnChange((options, _) => received.Add(options.RefreshIntervalMinutes));
        removed.Dispose();

        File.WriteAllText(settingsPath, WithRefreshInterval(30));

        Assert.True(monitor.Reload());
        Assert.Equal(30, Assert.Single(received));
    }

    // The watcher never fires during these tests: every reload is explicit.
    private static ProtectionSettingsMonitor CreateManualMonitor(TemporaryDirectory directory)
    {
        return new ProtectionSettingsMonitor(
            directory.Path,
            NullLogger<ProtectionSettingsMonitor>.Instance,
            debounce: TimeSpan.FromHours(1));
    }

    private static string WithRefreshInterval(int minutes)
    {
        return UserSettings.Replace(
            "\"RefreshIntervalMinutes\": 15",
            $"\"RefreshIntervalMinutes\": {minutes}",
            StringComparison.Ordinal);
    }

    [Fact]
    public void CliConfiguration_FileOverridesTheEmbeddedDefaults()
    {
        using var directory = new TemporaryDirectory();
        File.WriteAllText(directory.Combine(AppConfiguration.SettingsFileName), UserSettings);

        var options = AppConfiguration.LoadOptions(directory.Path);

        Assert.Equal(15, options.RefreshIntervalMinutes);
        Assert.True(options.CategoryLists["adult"].Enabled);
    }

    [Fact]
    public void LoadOptions_UsesTheEmbeddedDefaultsWhenTheFileIsMissing()
    {
        using var directory = new TemporaryDirectory();

        var options = AppConfiguration.LoadOptions(directory.Path);

        Assert.Equal(60, options.RefreshIntervalMinutes);
        Assert.Contains("adult", options.CategoryLists.Keys);
        Assert.All(options.CategoryLists.Values, category => Assert.False(category.Enabled));
        // Without exempt users every account is filtered, as before users could be exempted.
        Assert.False(options.Users.HasExemptions);
        Assert.Equal(UserFilterMode.ActiveSession, options.Users.Mode);
    }

    [Fact]
    public void LoadOptions_UserArraysReplaceTheDefaultArraysAsAWhole()
    {
        using var directory = new TemporaryDirectory();
        File.WriteAllText(directory.Combine(AppConfiguration.SettingsFileName), """
            {
              "ParentalControl": {
                "CategoryLists": {
                  "adult": { "Enabled": true, "Urls": [ "https://example.org/my-list.txt" ] },
                  "social": { "Enabled": true, "Urls": [] }
                }
              }
            }
            """);

        var options = AppConfiguration.LoadOptions(directory.Path);

        Assert.Equal(["https://example.org/my-list.txt"], options.CategoryLists["adult"].Urls);
        Assert.Empty(options.CategoryLists["social"].Urls);
        Assert.NotEmpty(options.CategoryLists["gambling"].Urls);
    }

    [Fact]
    public void ServiceHost_ResolvesTheTrackingAndProtectionWorkers()
    {
        using var directory = new TemporaryDirectory();

        using var host = AppConfiguration.CreateHostBuilder([], directory.Path).Build();
        var hostedServices = host.Services.GetServices<IHostedService>().ToArray();

        Assert.Contains(hostedServices, service => service is TrackingWorker);
        Assert.Contains(hostedServices, service => service is ProtectionWorker);
        Assert.Contains(hostedServices, service => service is UserFilterMonitor);
        // The browsers are locked through the policies of Windows only, for now.
        Assert.Equal(OperatingSystem.IsWindows(), hostedServices.Any(service => service is BrowserPolicyMonitor));
    }

    [Fact]
    public void LoadOptions_ReadsWhoTheFilterAppliesTo()
    {
        using var directory = new TemporaryDirectory();
        File.WriteAllText(directory.Combine(AppConfiguration.SettingsFileName), """
            {
              "ParentalControl": {
                "Users": {
                  "Mode": "AnySession",
                  "Exempt": [ { "Sid": "S-1-5-21-1-2-3-1001", "Name": "Mamma" } ],
                  "Everyone": [ "malware", "configured" ]
                }
              }
            }
            """);

        var users = AppConfiguration.LoadOptions(directory.Path).Users;

        Assert.Equal(UserFilterMode.AnySession, users.Mode);
        Assert.True(users.HasExemptions);
        Assert.True(users.IsExempt("s-1-5-21-1-2-3-1001"));
        Assert.False(users.IsExempt("S-1-5-21-1-2-3-1002"));
        Assert.False(users.IsExempt(null));
        Assert.True(users.AppliesToEveryone("MALWARE"));
        Assert.True(users.AppliesToEveryone(ProtectionOptions.ManualCategory));
        Assert.False(users.AppliesToEveryone("adult"));
    }
}
