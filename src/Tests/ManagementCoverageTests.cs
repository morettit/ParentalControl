using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.UI.WPF;
using ParentalControl.UI.WPF.Localization;

namespace ParentalControl.Tests;

public sealed class ManagementCoverageTests
{
    [Fact]
    public async Task MaintenanceService_BackupAndIntegrity()
    {
        using var directory = new TemporaryDirectory();
        var options = new TrackingOptions
        {
            DatabasePath = directory.Combine("tracking.db"),
            BackupDirectory = directory.Combine("backups"),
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

    [Fact]
    public async Task RelayCommand_ReportsFailuresToTheErrorHandler()
    {
        Exception? reported = null;
        var command = new RelayCommand(
            () => throw new IOException("disk full"),
            exception => reported = exception);

        await command.ExecuteAsync();

        Assert.IsType<IOException>(reported);
        Assert.False(command.IsExecuting);
    }

    [Fact]
    public async Task RelayCommand_DoesNotOverlapRuns()
    {
        var gate = new TaskCompletionSource();
        var runs = 0;
        var command = new RelayCommand(async () =>
        {
            runs++;
            await gate.Task;
        });

        var first = command.ExecuteAsync();
        Assert.False(command.CanExecute(null));
        await command.ExecuteAsync();
        gate.SetResult();
        await first;

        Assert.Equal(1, runs);
        Assert.True(command.CanExecute(null));
    }

    [Theory]
    [InlineData("it-IT", "it-IT")]
    [InlineData("en-US", "en-US")]
    [InlineData("es-ES", "es-ES")]
    [InlineData("fr-FR", "fr-FR")]
    [InlineData("xx-XX", "it-IT")]
    [InlineData("", "it-IT")]
    public void UiLanguage_NormalizesSupportedCultures(
        string culture,
        string expected)
    {
        Assert.Equal(
            expected,
            UiStrings.NormalizeCulture(culture));
    }

    [Theory]
    [InlineData("it-IT", "Aggiorna")]
    [InlineData("en-US", "Refresh")]
    [InlineData("es-ES", "Actualizar")]
    [InlineData("fr-FR", "Actualiser")]
    [InlineData("xx-XX", "Aggiorna")]
    public void UiStrings_ReturnLocalizedRefreshText(
        string culture,
        string expected)
    {
        UiStrings.Apply(culture);
        Assert.Equal(expected, UiStrings.Get("Refresh"));
    }

    [Fact]
    public void UiStrings_MissingKeyAndUnknownCultureHaveSafeFallback()
    {
        Assert.Equal("MissingKeyThatDoesNotExist",
            UiStrings.Get("MissingKeyThatDoesNotExist"));
        UiStrings.Apply("unknown-culture");
        Assert.Equal("Aggiorna", UiStrings.Get("Refresh"));
    }

    [Theory]
    [InlineData("it-IT", "Italiano", "it.png")]
    [InlineData("en-US", "English", "us.png")]
    [InlineData("es-ES", "Español", "es.png")]
    [InlineData("fr-FR", "Français", "fr.png")]
    public void UiStrings_LoadsLanguageMetadataFromLocale(
        string culture,
        string expectedName,
        string expectedFlag)
    {
        var definition = UiStrings.GetLanguageDefinition(culture);

        Assert.NotNull(definition);
        Assert.Equal(expectedName, definition.Name);
        Assert.Equal(expectedFlag, definition.Flag);
    }

    [Theory]
    [InlineData("it-IT", "Da verificare")]
    [InlineData("en-US", "To verify")]
    [InlineData("es-ES", "Por verificar")]
    [InlineData("fr-FR", "À vérifier")]
    public void UiStrings_ReturnLocalizedVerificationStatus(
        string culture,
        string expected)
    {
        UiStrings.Apply(culture);
        Assert.Equal(expected, UiStrings.Get("ToVerify"));
    }

    [Theory]
    [InlineData("https://example.com/list.txt", true)]
    [InlineData("http://example.com/list", true)]
    [InlineData("example.com/list", false)]
    [InlineData("ftp://example.com/list", false)]
    [InlineData("", true)]
    public void CategoryUrlValidation_OnlyAllowsHttpOrHttps(
        string url,
        bool expected)
    {
        var category = new CategorySettingViewModel
        {
            Name = "test",
            UrlsText = url
        };
        var error = category[nameof(CategorySettingViewModel.UrlsText)];
        Assert.Equal(expected, string.IsNullOrEmpty(error));
    }

    [Theory]
    [InlineData("example.com", true)]
    [InlineData("sub.example.org", true)]
    [InlineData("example", false)]
    [InlineData("https://example.com", false)]
    [InlineData("", false)]
    public void DomainValidation_UsesExpectedRules(
        string domain,
        bool expected)
    {
        Assert.Equal(
            expected,
            MainViewModel.IsValidDomainName(domain));
    }

    [Theory]
    [InlineData("5", 5, 1440, true)]
    [InlineData("1440", 5, 1440, true)]
    [InlineData("4", 5, 1440, false)]
    [InlineData("abc", 5, 1440, false)]
    [InlineData("1441", 5, 1440, false)]
    public void IntegerValidation_UsesConfiguredRanges(
        string value,
        int minimum,
        int maximum,
        bool expected)
    {
        var error = MainViewModel.ValidateInteger(
            value,
            minimum,
            maximum,
            "Value");
        Assert.Equal(expected, string.IsNullOrEmpty(error));
    }

    [Fact]
    public void MainViewModel_DefaultsAndValidationCanBeConfigured()
    {
        var viewModel = new MainViewModel();

        Assert.NotNull(MainViewModel.AvailableLanguages);
        Assert.Contains("it-IT", MainViewModel.AvailableLanguages);
        Assert.NotEmpty(viewModel.HistoryPeriods);
        Assert.NotEmpty(viewModel.HistoryStatusOptions);

        viewModel.RefreshIntervalText = "4";
        Assert.NotEmpty(viewModel[nameof(MainViewModel.RefreshIntervalText)]);
        viewModel.RefreshIntervalText = "60";
        Assert.Empty(viewModel[nameof(MainViewModel.RefreshIntervalText)]);

        viewModel.UpstreamDns = "not a dns name!";
        Assert.NotEmpty(viewModel[nameof(MainViewModel.UpstreamDns)]);
        viewModel.UpstreamDns = "1.1.1.1";
        Assert.Empty(viewModel[nameof(MainViewModel.UpstreamDns)]);

        viewModel.DatabasePath = "relative.db";
        Assert.NotEmpty(viewModel[nameof(MainViewModel.DatabasePath)]);
        viewModel.DatabasePath = Path.Combine(
            Path.GetTempPath(),
            "tracking.db");
        Assert.Empty(viewModel[nameof(MainViewModel.DatabasePath)]);

        viewModel.BackupDirectory = "relative";
        Assert.NotEmpty(viewModel[nameof(MainViewModel.BackupDirectory)]);
        viewModel.BackupDirectory = Path.GetTempPath();
        Assert.Empty(viewModel[nameof(MainViewModel.BackupDirectory)]);

        viewModel.BackupCountText = "366";
        Assert.NotEmpty(viewModel[nameof(MainViewModel.BackupCountText)]);
        viewModel.BackupCountText = "7";
        Assert.Empty(viewModel[nameof(MainViewModel.BackupCountText)]);
    }

    [Fact]
    public void MainViewModel_HistoryPropertiesAndCaptureState()
    {
        var viewModel = new MainViewModel();
        viewModel.HistoryPageSize = 5;
        Assert.Equal(10, viewModel.HistoryPageSize);
        viewModel.HistoryPageSize = 500;
        Assert.Equal(100, viewModel.HistoryPageSize);
        Assert.Equal("1 / 1", viewModel.HistoryPageText);

        viewModel.HistoryDomainFilter = "example";
        viewModel.HistoryCategoryFilter = "adult";
        viewModel.HistorySourceFilter = "oisd";
        viewModel.HistoryStatusFilter = "blocked";
        viewModel.HistoryPeriod = "custom";
        viewModel.HistoryDateFrom = DateTime.Today.AddDays(-7);
        viewModel.HistoryDateTo = DateTime.Today;
        Assert.Equal("example", viewModel.HistoryDomainFilter);
        Assert.Equal("adult", viewModel.HistoryCategoryFilter);
        Assert.Equal("oisd", viewModel.HistorySourceFilter);
        Assert.Equal("blocked", viewModel.HistoryStatusFilter);
        Assert.Equal("custom", viewModel.HistoryPeriod);

        viewModel.SetCaptureState("cronologia");
        Assert.Equal(3, viewModel.History.Count);
        Assert.NotNull(viewModel.SelectedHistoryItem);
        Assert.Equal("1 / 1", viewModel.HistoryPageText);
    }

    [Fact]
    public void CategorySettingViewModel_ReportsNameAndUrlValidation()
    {
        var category = new CategorySettingViewModel();
        Assert.NotEmpty(category.ValidationErrors);
        Assert.NotEmpty(category[nameof(CategorySettingViewModel.Name)]);

        category.Name = "adult";
        category.UrlsText = "ftp://example.com/list\nhttps://example.com/list";
        var error = Assert.Single(category.ValidationErrors);
        Assert.Contains("ftp://example.com/list", error);
    }

    [Fact]
    public async Task MainViewModel_StatusCategoryAndBlockedDomainCommands()
    {
        using var directory = new TemporaryDirectory();
        var viewModel = new MainViewModel(
            WriteSettings(directory),
            new FakeTaskScheduler { Installed = true });

        await viewModel.RefreshStatusCommand.ExecuteAsync();
        Assert.Equal(UiStrings.Get("Installed"), viewModel.TaskStatus);
        Assert.Contains(UiStrings.Get("Installed"), viewModel.StatusText);

        var initialCount = viewModel.Categories.Count;
        await viewModel.AddCategoryCommand.ExecuteAsync();
        Assert.Equal(initialCount + 1, viewModel.Categories.Count);
        Assert.NotNull(viewModel.SelectedCategory);

        await viewModel.RemoveCategoryCommand.ExecuteAsync();
        Assert.Equal(initialCount, viewModel.Categories.Count);

        viewModel.BlockedDomain = "invalid";
        await viewModel.AddBlockedDomainCommand.ExecuteAsync();
        Assert.Equal("invalid", viewModel.BlockedDomain);

        viewModel.BlockedDomain = "extra.example";
        await viewModel.AddBlockedDomainCommand.ExecuteAsync();
        Assert.Equal("", viewModel.BlockedDomain);
    }

    [Fact]
    public async Task MainViewModel_ReportsMissingCliAndCommandFailures()
    {
        using var directory = new TemporaryDirectory();
        var scheduler = new FakeTaskScheduler
        {
            Failure = new FileNotFoundException("missing", "ParentalControl.exe")
        };
        var viewModel = new MainViewModel(WriteSettings(directory), scheduler);

        await viewModel.InstallTaskCommand.ExecuteAsync();
        Assert.Equal(UiStrings.Get("CliNotFound"), viewModel.StatusText);

        scheduler.Failure = new InvalidOperationException("schtasks unavailable");
        await viewModel.RefreshStatusCommand.ExecuteAsync();
        Assert.StartsWith(UiStrings.Get("OperationFailed"), viewModel.StatusText);
        Assert.Contains("schtasks unavailable", viewModel.StatusText);
    }

    [Theory]
    [InlineData("it-IT", "it.png")]
    [InlineData("en-US", "us.png")]
    [InlineData("es-ES", "es.png")]
    [InlineData("fr-FR", "fr.png")]
    [InlineData("xx-XX", "it.png")]
    public void LanguageFlagSourceConverter_ResolvesConfiguredAssets(
        string culture,
        string expectedSuffix)
    {
        var converter = new LanguageFlagSourceConverter();
        var result = converter.Convert(
            culture,
            typeof(string),
            null,
            CultureInfo.InvariantCulture)?.ToString();

        Assert.NotNull(result);
        Assert.Contains(expectedSuffix, result);
    }

    [Theory]
    [InlineData("it-IT", "Italiano")]
    [InlineData("en-US", "English")]
    [InlineData("es-ES", "Español")]
    [InlineData("fr-FR", "Français")]
    [InlineData("xx-XX", "Italiano")]
    public void LanguageNameConverter_ResolvesConfiguredNames(
        string culture,
        string expected)
    {
        var converter = new LanguageNameConverter();
        var result = converter.Convert(
            culture,
            typeof(string),
            null,
            CultureInfo.InvariantCulture);

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("127.0.0.1", true)]
    [InlineData("1.1.1.1:5353", true)]
    [InlineData("::1", true)]
    [InlineData("[2606:4700::1111]:53", true)]
    [InlineData("example.com", false)]
    [InlineData("1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("1.1.1.1:0", false)]
    [InlineData("invalid/domain", false)]
    public void MainViewModel_DnsAddressValidation(
        string value,
        bool expected)
    {
        Assert.Equal(expected, MainViewModel.IsValidDnsAddress(value));
    }

    [Theory]
    [InlineData("127.0.0.1", 53, true)]
    [InlineData("[::1]", 53, true)]
    [InlineData("127.0.0.1:5353", 53, false)]
    [InlineData("[::1]:5353", 53, false)]
    [InlineData("1.1.1.1", 53, false)]
    public void MainViewModel_DetectsUpstreamPointingToTheLocalProxy(
        string upstream,
        int dnsPort,
        bool expected)
    {
        Assert.Equal(expected, MainViewModel.IsLocalProxyAddress(upstream, dnsPort));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("relative.db", false)]
    [InlineData("C:\\temp\\tracking.db", true)]
    [InlineData("/tmp/tracking.db", false)]
    public void MainViewModel_AbsolutePathValidation(
        string value,
        bool expected)
    {
        Assert.Equal(expected, MainViewModel.IsValidAbsolutePath(value));
    }

    [Fact]
    public void MainViewModel_IndexerCoversEverySettingAndUnknownColumn()
    {
        var viewModel = new MainViewModel
        {
            RefreshIntervalText = "4",
            UpstreamDns = "",
            DatabasePath = "",
            BackupDirectory = "",
            BackupCountText = "0",
            BlockedDomain = "invalid/domain"
        };

        Assert.NotEmpty(viewModel[nameof(MainViewModel.RefreshIntervalText)]);
        Assert.NotEmpty(viewModel[nameof(MainViewModel.UpstreamDns)]);
        Assert.NotEmpty(viewModel[nameof(MainViewModel.DatabasePath)]);
        Assert.NotEmpty(viewModel[nameof(MainViewModel.BackupDirectory)]);
        Assert.NotEmpty(viewModel[nameof(MainViewModel.BackupCountText)]);
        Assert.NotEmpty(viewModel[nameof(MainViewModel.BlockedDomain)]);
        Assert.Empty(viewModel["UnknownColumn"]);

        viewModel.BlockedDomain = "";
        Assert.Empty(viewModel[nameof(MainViewModel.BlockedDomain)]);
        viewModel.BlockedDomain = "example.com";
        Assert.Empty(viewModel[nameof(MainViewModel.BlockedDomain)]);
    }

    [Fact]
    public void CategorySettingViewModel_CoversNameAndUrlBranches()
    {
        var category = new CategorySettingViewModel
        {
            Name = " ",
            Enabled = true,
            UrlsText = "https://example.com/list\nbad://example.com/list\n"
        };

        Assert.NotEmpty(category[nameof(CategorySettingViewModel.Name)]);
        Assert.NotEmpty(category[nameof(CategorySettingViewModel.UrlsText)]);
        Assert.Equal(2, category.ValidationErrors.Count());
        Assert.Contains(category.ValidationErrors,
            error => error.Contains("bad://example.com/list"));

        category.Name = "adult";
        category.UrlsText = "https://example.com/list\nhttp://example.org/list";
        Assert.Empty(category[nameof(CategorySettingViewModel.Name)]);
        Assert.Empty(category[nameof(CategorySettingViewModel.UrlsText)]);
        Assert.Empty(category.ValidationErrors);
    }

    [Fact]
    public void LanguageConverters_CoverFallbacksAndConvertBack()
    {
        var flag = new LanguageFlagConverter();
        Assert.Equal("🇮🇹", flag.Convert(
            "it-IT",
            typeof(string),
            null,
            CultureInfo.InvariantCulture));
        Assert.Equal("🇺🇸", flag.Convert(
            "en-US",
            typeof(string),
            null,
            CultureInfo.InvariantCulture));
        Assert.Equal("🇪🇸", flag.Convert(
            "es-ES",
            typeof(string),
            null,
            CultureInfo.InvariantCulture));
        Assert.Equal("🇫🇷", flag.Convert(
            "fr-FR",
            typeof(string),
            null,
            CultureInfo.InvariantCulture));
        Assert.Equal("🌐", flag.Convert(
            "unknown",
            typeof(string),
            null,
            CultureInfo.InvariantCulture));

        var flagSource = new LanguageFlagSourceConverter();
        Assert.Contains("it.png",
            flagSource.Convert(
                "it-IT",
                typeof(string),
                null,
                CultureInfo.InvariantCulture)?.ToString());
        Assert.Contains("it.png",
            flagSource.Convert(
                "xx-XX",
                typeof(string),
                null,
                CultureInfo.InvariantCulture)?.ToString());

        var name = new LanguageNameConverter();
        Assert.Equal("Italiano", name.Convert(
            "it-IT",
            typeof(string),
            null,
            CultureInfo.InvariantCulture));
        Assert.Equal("Italiano", name.Convert(
            "xx-XX",
            typeof(string),
            null,
            CultureInfo.InvariantCulture));

        Assert.Throws<NotSupportedException>(() =>
            flag.ConvertBack(
                "🇮🇹",
                typeof(string),
                null,
                CultureInfo.InvariantCulture));
        Assert.Throws<NotSupportedException>(() =>
            flagSource.ConvertBack(
                "it.png",
                typeof(string),
                null,
                CultureInfo.InvariantCulture));
        Assert.Throws<NotSupportedException>(() =>
            name.ConvertBack(
                "Italiano",
                typeof(string),
                null,
                CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task MainViewModel_DatabaseCommandsWorkOnATemporaryDatabase()
    {
        using var directory = new TemporaryDirectory();
        var viewModel = new MainViewModel(WriteSettings(directory), new FakeTaskScheduler());

        await viewModel.IntegrityCommand.ExecuteAsync();
        Assert.Equal(UiStrings.Get("IntegrityOk"), viewModel.StatusText);

        await viewModel.BackupCommand.ExecuteAsync();
        Assert.StartsWith(UiStrings.Get("BackupCreated"), viewModel.StatusText);
        var backups = Directory.GetFiles(directory.Combine("backups"), "tracking-*.db").Length;

        await viewModel.RepairCommand.ExecuteAsync();
        Assert.Equal(UiStrings.Get("RepairOk"), viewModel.StatusText);

        await viewModel.RefreshHistoryCommand.ExecuteAsync();
        Assert.StartsWith(UiStrings.Get("HistoryLoaded"), viewModel.StatusText);
        Assert.Equal(backups, Directory.GetFiles(directory.Combine("backups"), "tracking-*.db").Length);
    }

    [Fact]
    public async Task MainViewModel_SaveSettingsReplacesTheFileAndKeepsABackup()
    {
        using var directory = new TemporaryDirectory();
        var settingsPath = WriteSettings(directory, dnsPort: 5300);
        var viewModel = new MainViewModel(settingsPath, new FakeTaskScheduler())
        {
            RefreshIntervalText = "45",
            UpstreamDns = "9.9.9.9:5353",
            BackupCountText = "4"
        };

        await viewModel.SaveSettingsCommand.ExecuteAsync();

        var saved = JsonNode.Parse(await File.ReadAllTextAsync(settingsPath))!;
        Assert.Equal(45, saved["ParentalControl"]!["RefreshIntervalMinutes"]!.GetValue<int>());
        Assert.Equal("9.9.9.9:5353", saved["ParentalControl"]!["Tracking"]!["UpstreamDns"]!.GetValue<string>());
        Assert.Null(saved["ParentalControl"]!["Tracking"]!["SchemaVersion"]);
        // The DNS port is not editable in the UI: a value set by hand is preserved.
        Assert.Equal(5300, saved["ParentalControl"]!["Tracking"]!["DnsPort"]!.GetValue<int>());
        Assert.Equal("kept", saved["Custom"]!.GetValue<string>());
        Assert.Single(Directory.GetFiles(directory.Path, "appsettings.json.backup-*"));
        Assert.False(File.Exists(settingsPath + ".tmp"));
    }

    [Fact]
    public async Task MainViewModel_SavesIntoTheProtectedCopyOnceTheProtectionIsInstalled()
    {
        using var directory = new TemporaryDirectory();
        var localPath = WriteSettings(directory);
        var installedDirectory = Directory.CreateDirectory(directory.Combine("installed")).FullName;
        var installedPath = Path.Combine(installedDirectory, "appsettings.json");
        var scheduler = new FakeTaskScheduler
        {
            // Simulates the deployment of the settings into the protected directory.
            OnInstall = () => File.Copy(localPath, installedPath)
        };
        var viewModel = new MainViewModel(
            () => InstallationPaths.ResolveSettingsPath(directory.Path, installedDirectory),
            scheduler);

        await viewModel.InstallTaskCommand.ExecuteAsync();
        viewModel.RefreshIntervalText = "30";
        await viewModel.SaveSettingsCommand.ExecuteAsync();

        var installed = JsonNode.Parse(await File.ReadAllTextAsync(installedPath))!;
        var local = JsonNode.Parse(await File.ReadAllTextAsync(localPath))!;
        Assert.Equal(30, installed["ParentalControl"]!["RefreshIntervalMinutes"]!.GetValue<int>());
        Assert.Equal(60, local["ParentalControl"]!["RefreshIntervalMinutes"]!.GetValue<int>());
        Assert.Contains(installedPath, viewModel.StatusText);
    }

    [Fact]
    public async Task MainViewModel_ExplainsThatProtectedSettingsRequireAnAdministrator()
    {
        using var directory = new TemporaryDirectory();
        var settingsPath = WriteSettings(directory);
        var original = await File.ReadAllTextAsync(settingsPath);
        var viewModel = new MainViewModel(settingsPath, new FakeTaskScheduler())
        {
            RefreshIntervalText = "30"
        };
        File.SetAttributes(settingsPath, FileAttributes.ReadOnly);
        try
        {
            await viewModel.SaveSettingsCommand.ExecuteAsync();
        }
        finally
        {
            foreach (var file in Directory.GetFiles(directory.Path))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }

        Assert.StartsWith(UiStrings.Get("SettingsRequireAdministrator"), viewModel.StatusText);
        Assert.Equal(original, await File.ReadAllTextAsync(settingsPath));
        Assert.False(File.Exists(settingsPath + ".tmp"));
    }

    [Fact]
    public void MainViewModel_RejectsInvalidSettingsWithoutWriting()
    {
        using var directory = new TemporaryDirectory();
        var settingsPath = WriteSettings(directory);
        var original = File.ReadAllText(settingsPath);
        var viewModel = new MainViewModel(settingsPath, new FakeTaskScheduler())
        {
            UpstreamDns = "127.0.0.1"
        };

        Assert.Equal(UiStrings.Get("ValidationDnsLoop"), viewModel[nameof(MainViewModel.UpstreamDns)]);
        viewModel.SaveSettingsCommand.Execute(null);

        Assert.Contains(UiStrings.Get("ValidationDnsLoop"), viewModel.StatusText);
        Assert.Equal(original, File.ReadAllText(settingsPath));
    }

    [Fact]
    public void MainViewModel_PersistsTheLanguageImmediately()
    {
        using var directory = new TemporaryDirectory();
        var settingsPath = WriteSettings(directory);
        var viewModel = new MainViewModel(settingsPath, new FakeTaskScheduler());

        viewModel.SelectedLanguage = "en-US";

        var saved = JsonNode.Parse(File.ReadAllText(settingsPath))!;
        Assert.Equal("en-US", saved["ParentalControl"]!["Ui"]!["Language"]!.GetValue<string>());
        Assert.Equal("en-US", viewModel.SelectedLanguage);
        UiStrings.Apply("it-IT");
    }

    [Fact]
    public void BuildHistoryCsv_QuotesValuesAndNeutralizesFormulas()
    {
        var csv = MainViewModel.BuildHistoryCsv([
            new TrackingHistoryItem
            {
                Timestamp = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero),
                Domain = "=HYPERLINK(\"http://evil\").blocked.example",
                Category = "adult",
                Source = "test",
                Blocked = true
            }
        ]);

        Assert.Contains("\"'=HYPERLINK(\"\"http://evil\"\").blocked.example\"", csv);
        Assert.Contains("\"adult\"", csv);
        Assert.Contains("\"2026-12-08T12:00:00.0000000+00:00\"", csv);
    }

    private static string WriteSettings(TemporaryDirectory directory, int dnsPort = 53)
    {
        var root = new JsonObject
        {
            ["Custom"] = "kept",
            ["ParentalControl"] = new JsonObject
            {
                ["BlockedDomains"] = new JsonArray(),
                ["CategoryLists"] = new JsonObject(),
                ["RefreshIntervalMinutes"] = 60,
                ["UpdateHostsFile"] = true,
                ["Tracking"] = new JsonObject
                {
                    ["Enabled"] = true,
                    ["DatabasePath"] = directory.Combine("tracking.db"),
                    ["BackupDirectory"] = directory.Combine("backups"),
                    ["BackupCount"] = 3,
                    ["SchemaVersion"] = 2,
                    ["DnsPort"] = dnsPort,
                    ["UpstreamDns"] = "1.1.1.1"
                },
                ["Ui"] = new JsonObject
                {
                    ["Language"] = "it-IT"
                }
            }
        };
        var path = directory.Combine("appsettings.json");
        File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true
        }));
        return path;
    }

    private sealed class FakeTaskScheduler : ITaskSchedulerService
    {
        public bool Installed { get; set; }
        public Exception? Failure { get; set; }
        public Action? OnInstall { get; init; }

        public Task<ProtectionInstallation> GetInstallationAsync(CancellationToken cancellationToken = default)
        {
            return Failure is null
                ? Task.FromResult(Installed ? ProtectionInstallation.Task : ProtectionInstallation.None)
                : Task.FromException<ProtectionInstallation>(Failure);
        }

        public Task<bool> InstallAsync(CancellationToken cancellationToken = default)
        {
            if (Failure is not null)
            {
                return Task.FromException<bool>(Failure);
            }
            OnInstall?.Invoke();
            return Task.FromResult(true);
        }

        public Task<bool> RemoveAsync(CancellationToken cancellationToken = default)
        {
            return Failure is null
                ? Task.FromResult(true)
                : Task.FromException<bool>(Failure);
        }
    }
}