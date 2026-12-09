using System.IO;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ParentalControl.Application;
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

    [Theory]
    [InlineData("example.com", true)]
    [InlineData("sub.example.org", true)]
    [InlineData("example", false)]
    [InlineData("https://example.com", false)]
    [InlineData("", false)]
    public void DomainValidation_RejectsInvalidValues(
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
    public void IntegerValidation_AppliesRange(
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

        viewModel.DnsPortText = "65536";
        Assert.NotEmpty(viewModel[nameof(MainViewModel.DnsPortText)]);
        viewModel.DnsPortText = "53";
        Assert.Empty(viewModel[nameof(MainViewModel.DnsPortText)]);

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
        Assert.Contains(category.ValidationErrors,
            error => error.Contains("Invalid category URL"));
    }

    [Fact]
    public async Task MainViewModel_StatusCategoryAndBlockedDomainCommands()
    {
        var viewModel = new MainViewModel();

        viewModel.RefreshStatusCommand.Execute(null);
        await Task.Delay(100);
        Assert.False(string.IsNullOrWhiteSpace(viewModel.StatusText));

        var initialCount = viewModel.Categories.Count;
        viewModel.AddCategoryCommand.Execute(null);
        Assert.Equal(initialCount + 1, viewModel.Categories.Count);
        Assert.NotNull(viewModel.SelectedCategory);

        viewModel.RemoveCategoryCommand.Execute(null);
        Assert.Equal(initialCount, viewModel.Categories.Count);

        viewModel.BlockedDomain = "invalid";
        viewModel.AddBlockedDomainCommand.Execute(null);
        Assert.Equal("invalid", viewModel.BlockedDomain);

        viewModel.BlockedDomain = "extra.example";
        viewModel.AddBlockedDomainCommand.Execute(null);
        Assert.Equal("", viewModel.BlockedDomain);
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
    [InlineData("::1", true)]
    [InlineData("example.com", true)]
    [InlineData("invalid/domain", false)]
    public void MainViewModel_DnsAddressValidation(
        string value,
        bool expected)
    {
        Assert.Equal(expected, MainViewModel.IsValidDnsAddress(value));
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
            DnsPortText = "70000",
            UpstreamDns = "",
            DatabasePath = "",
            BackupDirectory = "",
            BackupCountText = "0",
            BlockedDomain = "invalid/domain"
        };

        Assert.NotEmpty(viewModel[nameof(MainViewModel.RefreshIntervalText)]);
        Assert.NotEmpty(viewModel[nameof(MainViewModel.DnsPortText)]);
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
        Assert.Contains(category.ValidationErrors,
            error => error.Contains("Category name is required"));
        Assert.Contains(category.ValidationErrors,
            error => error.Contains("Invalid category URL"));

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
    public async Task MainViewModel_TemporaryDatabaseCommandsAndCsv()
    {
        var tempDirectory = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        var appSettingsPath = Path.Combine(
            AppContext.BaseDirectory,
            "appsettings.json");
        var originalAppSettings = File.Exists(appSettingsPath)
            ? await File.ReadAllTextAsync(appSettingsPath)
            : null;

        var databasePath = Path.Combine(tempDirectory, "tracking.db");
        var backupDirectory = Path.Combine(tempDirectory, "backups");
        var root = new JsonObject
        {
            ["ParentalControl"] = new JsonObject
            {
                ["BlockedDomains"] = new JsonArray(),
                ["CategoryLists"] = new JsonObject(),
                ["RefreshIntervalMinutes"] = 60,
                ["UpdateHostsFile"] = true,
                ["Tracking"] = new JsonObject
                {
                    ["Enabled"] = true,
                    ["DatabasePath"] = databasePath,
                    ["BackupDirectory"] = backupDirectory,
                    ["BackupCount"] = 3,
                    ["SchemaVersion"] = 2,
                    ["DnsPort"] = 53,
                    ["UpstreamDns"] = "1.1.1.1"
                },
                ["Ui"] = new JsonObject
                {
                    ["Language"] = "it-IT"
                }
            }
        };
        await File.WriteAllTextAsync(
            appSettingsPath,
            root.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true
            }));

        try
        {
            var viewModel = new MainViewModel();

            viewModel.RefreshHistoryCommand.Execute(null);
            await Task.Delay(300);
            Assert.False(string.IsNullOrWhiteSpace(viewModel.StatusText));

            viewModel.IntegrityCommand.Execute(null);
            await Task.Delay(300);

            viewModel.BackupCommand.Execute(null);
            await Task.Delay(300);
            Assert.Contains("Backup", viewModel.StatusText);

            viewModel.RepairCommand.Execute(null);
            await Task.Delay(300);

            viewModel.SelectedLanguage = "en-US";
            await Task.Delay(300);
            Assert.Equal("en-US", viewModel.SelectedLanguage);

            viewModel.RefreshIntervalText = "60";
            viewModel.DnsPortText = "53";
            viewModel.UpstreamDns = "1.1.1.1";
            viewModel.DatabasePath = databasePath;
            viewModel.BackupDirectory = backupDirectory;
            viewModel.BackupCountText = "3";
            viewModel.SaveSettingsCommand.Execute(null);
            await Task.Delay(300);

            var csv = MainViewModel.BuildHistoryCsv([
                new TrackingHistoryItem
                {
                    Timestamp = new DateTimeOffset(
                        2026,
                        12,
                        8,
                        12,
                        0,
                        0,
                        TimeSpan.Zero),
                    Domain = "example.com",
                    Category = "adult",
                    Source = "test",
                    Blocked = true
                }
            ]);
            Assert.Contains("\"example.com\"", csv);
            Assert.Contains("\"adult\"", csv);
        }
        finally
        {
            if (originalAppSettings is null)
            {
                File.Delete(appSettingsPath);
            }
            else
            {
                await File.WriteAllTextAsync(
                    appSettingsPath,
                    originalAppSettings);
            }

            try
            {
                Directory.Delete(tempDirectory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Fact]
    public async Task ProtectionRunner_CLIStatusIntegrityBackupRepairAndReset()
    {
        var tempDirectory = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        var appSettingsPath = Path.Combine(
            AppContext.BaseDirectory,
            "appsettings.json");
        var originalAppSettings = File.Exists(appSettingsPath)
            ? await File.ReadAllTextAsync(appSettingsPath)
            : null;

        var databasePath = Path.Combine(tempDirectory, "tracking.db");
        var backupDirectory = Path.Combine(tempDirectory, "backups");
        var root = new JsonObject
        {
            ["ParentalControl"] = new JsonObject
            {
                ["BlockedDomains"] = new JsonArray("example.com"),
                ["CategoryLists"] = new JsonObject(),
                ["RefreshIntervalMinutes"] = 60,
                ["UpdateHostsFile"] = false,
                ["Tracking"] = new JsonObject
                {
                    ["Enabled"] = true,
                    ["DatabasePath"] = databasePath,
                    ["BackupDirectory"] = backupDirectory,
                    ["BackupCount"] = 3,
                    ["SchemaVersion"] = 2,
                    ["DnsPort"] = 53,
                    ["UpstreamDns"] = "1.1.1.1"
                }
            }
        };
        await File.WriteAllTextAsync(
            appSettingsPath,
            root.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true
            }));

        var originalOut = Console.Out;
        var originalError = Console.Error;
        await using var output = new StringWriter();
        await using var error = new StringWriter();
        Console.SetOut(output);
        Console.SetError(error);

        try
        {
            Assert.Equal(0, await ProtectionRunner.StatusAsync());
            Assert.Contains("\"TrackingEnabled\": true", output.ToString());

            Assert.Equal(0, await ProtectionRunner.IntegrityCheckAsync());
            Assert.Equal(0, await ProtectionRunner.BackupDatabaseAsync());
            Assert.Equal(0, await ProtectionRunner.RepairDatabaseAsync());
            Assert.Equal(2, await ProtectionRunner.ResetDatabaseAsync(false));
            Assert.Equal(0, await ProtectionRunner.ResetDatabaseAsync(true));

            Assert.Equal(0, await ProtectionRunner.ApplyNowAsync());
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
            if (originalAppSettings is null)
            {
                File.Delete(appSettingsPath);
            }
            else
            {
                await File.WriteAllTextAsync(appSettingsPath, originalAppSettings);
            }
            try
            {
                Directory.Delete(tempDirectory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
