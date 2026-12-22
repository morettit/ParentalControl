using Microsoft.Extensions.Logging.Abstractions;
using ParentalControl.Application;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Platform;
using ParentalControl.Tracking;
using ParentalControl.UI;

namespace ParentalControl.Tests;

public sealed class SafeCoverageExpansionTests
{
    // The names the installation gives to the CLI and to the interface on this system; the
    // interface of macOS is an application bundle of its own, which the installation never copies.
    private static readonly string Cli = InstallationLayout.Current.CliExecutableName;
    private static readonly string? Interface = InstallationLayout.Current.InterfaceExecutableName;

    [Fact]
    public void HostsHelpers_MergeReplaceAndRemoveManagedSection()
    {
        const string original = "127.0.0.1 localhost\n";
        var merged = HostsBlocker.MergeManagedHostsContent(
            original,
            ["example.com", "www.example.com"]);

        Assert.Contains("# BEGIN PARENTAL-CONTROL", merged);
        Assert.Contains("0.0.0.0 example.com", merged);
        Assert.Contains("0.0.0.0 www.example.com", merged);
        Assert.Contains("# END PARENTAL-CONTROL", merged);

        var replaced = HostsBlocker.MergeManagedHostsContent(
            merged,
            ["other.example"]);
        Assert.DoesNotContain("0.0.0.0 example.com", replaced);
        Assert.Contains("0.0.0.0 other.example", replaced);

        var removed = HostsBlocker.RemoveManagedHostsContent(replaced);
        Assert.DoesNotContain("# BEGIN PARENTAL-CONTROL", removed);
        Assert.Contains("127.0.0.1 localhost", removed);
        Assert.Equal(original, HostsBlocker.RemoveManagedHostsContent(original));
    }

    [Fact]
    public void Deploy_SeedsTheSettingsOnceAndKeepsThemOnReinstall()
    {
        using var directory = new TemporaryDirectory();
        var source = Directory.CreateDirectory(directory.Combine("source")).FullName;
        var installed = directory.Combine("installed");
        var executable = Path.Combine(source, Cli);
        File.WriteAllText(executable, "v1");
        // Read like the configuration does, comments included.
        const string initial = "{ // edited before installing\n \"ParentalControl\": { \"RefreshIntervalMinutes\": 30 } }";
        File.WriteAllText(Path.Combine(source, "appsettings.json"), initial);
        Directory.CreateDirectory(Path.Combine(source, "Localization", "Locales"));
        File.WriteAllText(Path.Combine(source, "Localization", "Locales", "it-IT.json"), "{}");

        var installedExecutable = ApplicationFiles.Deploy(executable, installed);

        Assert.Equal(Path.Combine(installed, Cli), installedExecutable);
        Assert.Equal(initial, File.ReadAllText(Path.Combine(installed, "appsettings.json")));
        Assert.True(File.Exists(Path.Combine(installed, "Localization", "Locales", "it-IT.json")));

        // Settings saved from the UI after the installation survive a reinstall or an update.
        File.WriteAllText(Path.Combine(installed, "appsettings.json"), "edited");
        File.WriteAllText(executable, "v2");
        ApplicationFiles.Deploy(executable, installed);

        Assert.Equal("v2", File.ReadAllText(Path.Combine(installed, Cli)));
        Assert.Equal("edited", File.ReadAllText(Path.Combine(installed, "appsettings.json")));
    }

    [Theory]
    [InlineData("status.json", true)]
    [InlineData("status.json.tmp", true)]
    [InlineData("browser-policies.json", true)]
    [InlineData("browser-policies.json.tmp", true)]
    [InlineData("appsettings.json.tmp", true)]
    [InlineData("appsettings.json.backup-20261210-101500-000", true)]
    [InlineData("appsettings.json", false)]
    [InlineData("ParentalControl.exe", false)]
    [InlineData("Localization/status.json", false)]
    public void Deploy_NeverCopiesFilesProducedAtRuntime(string relativePath, bool expected)
    {
        Assert.Equal(expected, ApplicationFiles.IsRuntimeFile(relativePath));
    }

    // A multi-file build has a folder of its own, copied whole except what a run left there.
    [Fact]
    public void Deploy_CopiesAMultiFileBuildWithoutItsRuntimeFiles()
    {
        using var directory = new TemporaryDirectory();
        var source = Directory.CreateDirectory(directory.Combine("source")).FullName;
        var installed = directory.Combine("installed");
        File.WriteAllText(Path.Combine(source, Cli), "v1");
        File.WriteAllText(Path.Combine(source, "ParentalControl.dll"), "assembly");
        File.WriteAllText(Path.Combine(source, "status.json"), "{}");
        File.WriteAllText(Path.Combine(source, "appsettings.json.backup-20261210-101500-000"), "{}");

        var installedExecutable = ApplicationFiles.Deploy(Path.Combine(source, Cli), installed);

        Assert.Equal(Path.Combine(installed, Cli), installedExecutable);
        Assert.Equal(
            new[] { "ParentalControl.dll", Cli }.Order(StringComparer.Ordinal),
            Directory.GetFiles(installed).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    // A release executable downloaded next to other files takes only its own files along, with
    // the names the interface and the uninstallation look for.
    [Fact]
    public void Deploy_CopiesOnlyTheFilesOfASingleFileRelease()
    {
        using var directory = new TemporaryDirectory();
        var downloads = Directory.CreateDirectory(directory.Combine("Downloads")).FullName;
        var installed = directory.Combine("installed");
        var executable = Path.Combine(downloads, "ParentalControl-CLI-v2.0.0-win-x64.exe");
        File.WriteAllText(executable, "cli");
        File.WriteAllText(Path.Combine(downloads, Interface ?? "ParentalControl.UI"), "interface");
        File.WriteAllText(Path.Combine(downloads, "appsettings.json"), "{ \"ConnectionStrings\": { \"Main\": \"x\" } }");
        File.WriteAllText(Path.Combine(downloads, "holiday.jpg"), "photo");
        Directory.CreateDirectory(Path.Combine(downloads, "Projects"));
        File.WriteAllText(Path.Combine(downloads, "Projects", "notes.txt"), "notes");
        Directory.CreateDirectory(Path.Combine(downloads, "Localization", "Locales"));
        File.WriteAllText(Path.Combine(downloads, "Localization", "Locales", "de-DE.json"), "{}");
        File.WriteAllText(Path.Combine(downloads, "Localization", "Locales", "readme.txt"), "text");
        Directory.CreateDirectory(Path.Combine(downloads, "Assets", "Flags"));
        File.WriteAllText(Path.Combine(downloads, "Assets", "Flags", "de.png"), "flag");

        var installedExecutable = ApplicationFiles.Deploy(executable, installed);

        Assert.Equal(Path.Combine(installed, Cli), installedExecutable);
        Assert.Equal("cli", File.ReadAllText(installedExecutable));
        Assert.Equal(
            new[]
            {
                Path.Combine("Assets", "Flags", "de.png"),
                Path.Combine("Localization", "Locales", "de-DE.json"),
                Cli,
                Interface
            }.OfType<string>().Order(StringComparer.Ordinal),
            Directory.GetFiles(installed, "*", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(installed, file))
                .Order(StringComparer.Ordinal));
    }

    // The single-file executable of Linux and macOS keeps SQLite next to it, as a library the
    // installed program needs too; the symbols and the libraries of other systems stay behind.
    [OSFact("linux", "macos")]
    public void Deploy_TakesTheNativeLibrariesOfASingleFileReleaseAlong()
    {
        using var directory = new TemporaryDirectory();
        var release = Directory.CreateDirectory(directory.Combine("ParentalControl-CLI-v2.1.0")).FullName;
        var installed = directory.Combine("installed");
        var executable = Path.Combine(release, Cli);
        var library = OperatingSystem.IsMacOS() ? "libe_sqlite3.dylib" : "libe_sqlite3.so";
        File.WriteAllText(executable, "cli");
        File.WriteAllText(Path.Combine(release, library), "sqlite");
        File.WriteAllText(Path.Combine(release, "e_sqlite3.dll"), "sqlite of Windows");
        File.WriteAllText(Path.Combine(release, "ParentalControl.pdb"), "symbols");

        ApplicationFiles.Deploy(executable, installed);

        Assert.Equal(
            new[] { Cli, library }.Order(StringComparer.Ordinal),
            Directory.GetFiles(installed).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("sqlite", File.ReadAllText(Path.Combine(installed, library)));
    }

    // Only a readable file with the application's section can become the installed settings:
    // without it the installation writes the settings built into the executable.
    [Theory]
    [InlineData(null)]
    [InlineData("{ \"ParentalControl\": { \"RefreshIntervalMinutes\": ")]
    [InlineData("{ \"ParentalControl\": [] }")]
    [InlineData("[ { \"ParentalControl\": {} } ]")]
    public void Deploy_LeavesSettingsWithoutTheApplicationSectionBehind(string? settings)
    {
        using var directory = new TemporaryDirectory();
        var downloads = Directory.CreateDirectory(directory.Combine("Downloads")).FullName;
        var installed = directory.Combine("installed");
        var executable = Path.Combine(downloads, "ParentalControl-CLI-v2.0.0-win-x64.exe");
        File.WriteAllText(executable, "cli");
        if (settings is not null)
        {
            File.WriteAllText(Path.Combine(downloads, "appsettings.json"), settings);
        }

        ApplicationFiles.Deploy(executable, installed);

        Assert.Equal(
            new[] { Cli },
            Directory.GetFiles(installed, "*", SearchOption.AllDirectories).Select(Path.GetFileName));
    }

    // Turning the protection on again from the installed interface runs the installed CLI:
    // its files are already in place, and an executable installed by an older release under
    // another name is copied under the name the interface runs.
    [Fact]
    public void Deploy_FromTheInstallationFolderKeepsItsFilesInPlace()
    {
        using var directory = new TemporaryDirectory();
        var installed = Directory.CreateDirectory(directory.Combine("installed")).FullName;
        var executable = Path.Combine(installed, Cli);
        var interfacePath = Path.Combine(installed, Interface ?? "ParentalControl.UI");
        File.WriteAllText(executable, "cli");
        File.WriteAllText(interfacePath, "interface");
        File.WriteAllText(Path.Combine(installed, "appsettings.json"), "{ \"ParentalControl\": {} }");

        using (File.Open(executable, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(executable, ApplicationFiles.Deploy(executable, installed));
        }

        var older = Path.Combine(installed, "ParentalControl-Light-v1.0.0-win-x64.exe");
        File.WriteAllText(older, "older cli");
        Assert.Equal(executable, ApplicationFiles.Deploy(older, installed));
        Assert.Equal("older cli", File.ReadAllText(executable));
        Assert.Equal("interface", File.ReadAllText(interfacePath));
    }

    [Fact]
    public void TrackingDnsHelpers_ParseNamesAndBuildBlockedResponses()
    {
        var request = TestDns.BuildQuery(0x1234, "example.com");

        Assert.Equal("example.com",
            DnsMessage.TryReadDnsName(request));
        Assert.Null(DnsMessage.TryReadDnsName(request.AsSpan(0, 11)));
        Assert.Null(DnsMessage.TryReadDnsName([0, 1, 2]));

        var response = DnsMessage.BuildBlockedDnsResponse(request);
        Assert.NotEmpty(response);
        Assert.Equal(request[0], response[0]);
        Assert.Equal(request[1], response[1]);
        Assert.Equal(0x80, response[2] & 0x80);
        Assert.Equal(1, response[7]);
    }

    [Fact]
    public void ProtectionRunner_BuildsStatusSnapshotWithoutSystemChanges()
    {
        var tempFile = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString("N") + ".db");
        File.WriteAllText(tempFile, "");
        try
        {
            var options = new ProtectionOptions
            {
                Tracking = new TrackingOptions
                {
                    Enabled = true,
                    DatabasePath = tempFile
                },
                UpdateHostsFile = true,
                RefreshIntervalMinutes = 30
            };
            var snapshot = ProtectionRunner.BuildStatusSnapshot(
                options,
                tempFile);

            Assert.True(snapshot.TrackingEnabled);
            Assert.True(snapshot.DatabaseExists);
            Assert.True(snapshot.UpdateHostsFile);
            Assert.Equal(30, snapshot.RefreshIntervalMinutes);
            Assert.Equal(tempFile, snapshot.DatabasePath);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Theory]
    [InlineData("--help", true)]
    [InlineData("--status", true)]
    [InlineData("--reset-db", true)]
    [InlineData("--save-settings", true)]
    [InlineData("--unknown", false)]
    [InlineData("", false)]
    public void CliCommandDispatcher_ResolvesSupportedCommands(
        string argument,
        bool expected)
    {
        var args = string.IsNullOrEmpty(argument)
            ? Array.Empty<string>()
            : new[] { argument };

        Assert.Equal(expected,
            CliCommandDispatcher.TryResolve(args, out var command));
        if (expected)
        {
            Assert.Equal(argument.ToLowerInvariant(), command);
        }
    }

    [Fact]
    public void CliCommandDispatcher_DetectsResetConfirmation()
    {
        Assert.True(CliCommandDispatcher.HasResetConfirmation(
            ["--reset-db", "--YES"]));
        Assert.False(CliCommandDispatcher.HasResetConfirmation(
            ["--reset-db"]));
    }

    [Theory]
    [InlineData(null, "dashboard", 0)]
    [InlineData("protezione", "protezione", 1)]
    [InlineData("CRONOLOGIA", "cronologia", 2)]
    [InlineData("impostazioni", "impostazioni", 3)]
    [InlineData("Utenti", "utenti", 3)]
    [InlineData("manutenzione", "manutenzione", 3)]
    [InlineData("database", "dashboard", 0)]
    [InlineData("unknown", "dashboard", 0)]
    public void StartupOptions_CaptureTabHelpers(
        string? tab,
        string expectedName,
        int expectedIndex)
    {
        Assert.Equal(expectedName, StartupOptions.ResolveCaptureTab(tab));
        Assert.Equal(expectedIndex, StartupOptions.ResolveCaptureTabIndex(tab));
    }

    [Fact]
    public void StartupOptions_ReadOptionReturnsTheValueAfterTheName()
    {
        string[] args = ["--capture-ui", "--UI-LANGUAGE", "en-GB", "--capture-tab"];

        Assert.Equal("en-GB", StartupOptions.ReadOption(args, "--ui-language"));
        // An option without a value, or a missing one, is ignored.
        Assert.Null(StartupOptions.ReadOption(args, "--capture-tab"));
        Assert.Null(StartupOptions.ReadOption(args, "--capture-output"));
    }

    [Fact]
    public async Task ProtectionWorker_EmptyAndDisabledCategoriesAreSafe()
    {
        using var cache = new TemporaryDirectory();
        var options = TestOptionsMonitor.Create(new ProtectionOptions
        {
            Tracking = new TrackingOptions { Enabled = false }
        });
        var tracking = new TrackingWorker(
            NullLogger<TrackingWorker>.Instance,
            options);
        var worker = new ProtectionWorker(
            NullLogger<ProtectionWorker>.Instance,
            options,
            TestHosts.CreateBlocker(),
            new BlocklistComposer(
                new CategoryListDownloader(
                    NullLogger<CategoryListDownloader>.Instance,
                    cache.Path),
                NullLogger<BlocklistComposer>.Instance),
            tracking);

        await worker.ApplyAsync(
            new ProtectionOptions
            {
                UpdateHostsFile = false,
                CategoryLists = new Dictionary<string, CategoryListOptions>
                {
                    ["adult"] = new CategoryListOptions { Enabled = false, Urls = [] }
                }
            },
            CancellationToken.None);
        Assert.Null(tracking.FindCategory("example.com"));

        await worker.ApplyAsync(
            new ProtectionOptions
            {
                BlockedDomains = [".Example.COM.", "www.example.org"],
                UpdateHostsFile = false,
                CategoryLists = new Dictionary<string, CategoryListOptions>
                {
                    ["adult"] = new CategoryListOptions { Enabled = true, Urls = [] }
                }
            },
            CancellationToken.None);

        Assert.Equal("configured", tracking.FindCategory("www.example.com"));
        Assert.Equal("configured", tracking.FindCategory("www.example.org"));
    }
}
