using System.IO;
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
}
