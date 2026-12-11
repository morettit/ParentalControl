using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Tracking;
using ParentalControl.Windows;

namespace ParentalControl.Application;

public static class AppConfiguration
{
    public const string SettingsFileName = InstallationPaths.SettingsFileName;
    private const string EmbeddedSettingsResource = "ParentalControl.appsettings.json";

    // The embedded appsettings.json is registered first, so it only supplies defaults:
    // the file next to the executable, environment variables and arguments override it.
    public static HostApplicationBuilder CreateHostBuilder(
        string[] args,
        string contentRoot)
    {
        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(ReadEmbeddedDefaults(
            Path.Combine(contentRoot, SettingsFileName)));
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = contentRoot,
            Configuration = configuration
        });

        builder.Services.AddSingleton(provider => new ProtectionSettingsMonitor(
            contentRoot,
            provider.GetRequiredService<ILogger<ProtectionSettingsMonitor>>(),
            args: args));
        builder.Services.AddSingleton<IOptionsMonitor<ProtectionOptions>>(provider =>
            provider.GetRequiredService<ProtectionSettingsMonitor>());
        builder.Services.AddSingleton(new ServiceStatusFile(
            Path.Combine(contentRoot, InstallationPaths.StatusFileName)));
        builder.Services.AddSingleton<HostsBlocker>();
        builder.Services.AddSingleton<CategoryListDownloader>();
        builder.Services.AddSingleton<BlocklistComposer>();
        builder.Services.AddSingleton<TrackingWorker>();
        builder.Services.AddHostedService(provider =>
            provider.GetRequiredService<TrackingWorker>());
        builder.Services.AddHostedService<ProtectionWorker>();
        builder.Services.AddSingleton<IUserSessionSource, WindowsUserSessions>();
        builder.Services.AddHostedService<UserFilterMonitor>();
        builder.Services.AddSingleton<IUserProfiles>(_ => RegistryUserProfiles.ForThisComputer());
        builder.Services.AddSingleton(provider => new BrowserPolicyManager(
            provider.GetRequiredService<IUserProfiles>(),
            new BrowserPolicyStateFile(Path.Combine(contentRoot, BrowserPolicyStateFile.FileName)),
            provider.GetRequiredService<ILogger<BrowserPolicyManager>>()));
        builder.Services.AddHostedService<BrowserPolicyMonitor>();
        builder.Services.AddWindowsService(options =>
        {
            options.ServiceName = WindowsRegistration.ServiceName;
        });
        return builder;
    }

    public static IConfigurationRoot Build(string baseDirectory, string[]? args = null)
    {
        var settingsPath = Path.Combine(Path.GetFullPath(baseDirectory), SettingsFileName);
        var builder = new ConfigurationBuilder()
            .AddInMemoryCollection(ReadEmbeddedDefaults(settingsPath))
            .AddJsonFile(settingsPath, optional: true, reloadOnChange: false);
        if (args is not null)
        {
            // Same precedence as the service host: environment variables, then arguments.
            builder.AddEnvironmentVariables().AddCommandLine(args);
        }
        return builder.Build();
    }

    public static ProtectionOptions LoadOptions(string baseDirectory, string[]? args = null)
    {
        return Build(baseDirectory, args)
            .GetSection(ProtectionOptions.SectionName)
            .Get<ProtectionOptions>()
            ?? new ProtectionOptions();
    }

    // Configuration merges arrays index by index: a default entry would survive beyond the end
    // of a shorter user array. Every array defined by the settings file therefore replaces the
    // corresponding default array as a whole.
    public static IReadOnlyCollection<KeyValuePair<string, string?>> ReadEmbeddedDefaults(
        string? settingsPath = null)
    {
        using var stream = typeof(AppConfiguration).Assembly
            .GetManifestResourceStream(EmbeddedSettingsResource);
        if (stream is null)
        {
            return [];
        }

        var userArrays = ReadArrayPaths(settingsPath);
        return new ConfigurationBuilder()
            .AddJsonStream(stream)
            .Build()
            .AsEnumerable()
            .Where(pair => pair.Value is not null)
            .Where(pair => !userArrays.Any(array => pair.Key.StartsWith(
                array + ConfigurationPath.KeyDelimiter,
                StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }

    private static List<string> ReadArrayPaths(string? settingsPath)
    {
        var paths = new List<string>();
        if (settingsPath is null || !File.Exists(settingsPath))
        {
            return paths;
        }

        try
        {
            using var document = JsonDocument.Parse(
                File.ReadAllText(settingsPath),
                new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                });
            CollectArrayPaths(document.RootElement, "", paths);
        }
        catch (JsonException)
        {
            // A malformed file is reported by the JSON configuration provider itself.
        }
        return paths;
    }

    private static void CollectArrayPaths(JsonElement element, string path, List<string> paths)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            paths.Add(path);
            return;
        }

        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                CollectArrayPaths(
                    property.Value,
                    path.Length == 0
                        ? property.Name
                        : ConfigurationPath.Combine(path, property.Name),
                    paths);
            }
        }
    }
}
