using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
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

        var builder = AppConfiguration.CreateHostBuilder([], directory.Path);
        var options = builder.Configuration
            .GetSection(ProtectionOptions.SectionName)
            .Get<ProtectionOptions>()!;

        Assert.Equal(15, options.RefreshIntervalMinutes);
        Assert.True(options.CategoryLists["adult"].Enabled);
        Assert.Equal("9.9.9.9", options.Tracking.UpstreamDns);
        Assert.NotEmpty(options.CategoryLists["adult"].Urls);
        Assert.False(options.CategoryLists["gambling"].Enabled);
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
    }
}
