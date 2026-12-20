using System.Globalization;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.UI;
using ParentalControl.UI.Localization;
using ParentalControl.UI.WPF;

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
    [InlineData("en-GB", "en-GB")]
    [InlineData("en-US", "en-GB")]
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
    [InlineData("en-GB", "Refresh")]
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
    [InlineData("en-GB", "English", "gb.png")]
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

    // Updates never overwrite the installed settings, so their language list can still name
    // English as en-US, whose texts and flag no longer exist.
    [Fact]
    public void UiStrings_MigrateLanguagesListedByOlderVersions()
    {
        var italian = new UiStrings.LanguageDefinition("it-IT", "Italiano", "it.png");
        var american = new UiStrings.LanguageDefinition("en-US", "English", "us.png");
        var british = new UiStrings.LanguageDefinition("en-GB", "English", "gb.png");

        Assert.Equal(new[] { italian, british }, UiStrings.MigrateRenamedCultures([italian, american]));
        // Listed next to the current code, the old one is a language added on purpose.
        Assert.Equal(new[] { british, american }, UiStrings.MigrateRenamedCultures([british, american]));
    }

    [Theory]
    [InlineData("it-IT", "Da verificare")]
    [InlineData("en-GB", "To verify")]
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
    public void CategorySettingViewModel_ReportsNameAndUrlValidation()
    {
        var category = new CategorySettingViewModel();
        Assert.NotEmpty(category.ValidationErrors);
        Assert.NotEmpty(category[nameof(CategorySettingViewModel.Name)]);

        category.Name = "School";
        category.UrlsText = "ftp://example.com/list\nhttps://example.com/list";
        var error = Assert.Single(category.ValidationErrors);
        Assert.Contains("ftp://example.com/list", error);
    }

    [Theory]
    [InlineData("it-IT", "it.png")]
    [InlineData("en-GB", "gb.png")]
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
    [InlineData("en-GB", "English")]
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

        category.Name = "School";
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
        Assert.Equal("🇬🇧", flag.Convert(
            "en-GB",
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
    public void BuildHistoryCsv_QuotesValuesAndNeutralizesFormulas()
    {
        UiStrings.Apply("it-IT");
        var csv = MainViewModel.BuildHistoryCsv([
            new TrackingHistoryItem
            {
                Timestamp = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero),
                Domain = "=HYPERLINK(\"http://evil\").blocked.example",
                Category = "adult",
                UserName = "Marco"
            }
        ]);

        Assert.StartsWith("\"Timestamp\",\"Domain\",\"Category\",\"CategoryName\",\"User\"", csv);
        Assert.Contains("\"'=HYPERLINK(\"\"http://evil\"\").blocked.example\"", csv);
        Assert.Contains("\"adult\",\"Contenuti per adulti\",\"Marco\"", csv);
        Assert.Contains("\"2026-12-08T12:00:00.0000000+00:00\"", csv);
    }
}