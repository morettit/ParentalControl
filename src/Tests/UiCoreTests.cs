using System.Globalization;
using Microsoft.Extensions.Configuration;
using ParentalControl.Configuration;
using ParentalControl.UI;
using ParentalControl.UI.Localization;

namespace ParentalControl.Tests;

// The helpers of the view model that every interface shares: categories, settings built into
// the interface, times, preferences, unsaved changes and commands.
public sealed class UiCoreTests
{
    [Fact]
    public void CategoryCatalog_TranslatesOnlyThePredefinedCategories()
    {
        UiStrings.Apply("it-IT");
        Assert.Equal("Gioco d'azzardo", CategoryCatalog.GetDisplayName(" GAMBLING "));
        Assert.Equal("Aggiunti a mano", CategoryCatalog.GetDisplayName("configured"));
        Assert.Equal("School", CategoryCatalog.GetDisplayName("School"));
        Assert.Equal(UiStrings.Get("CustomCategoryDescription"), CategoryCatalog.GetDescription("School"));
        Assert.Equal(UiStrings.Get("CategoryDescription.tracking"), CategoryCatalog.GetDescription("Tracking"));
        Assert.True(CategoryCatalog.IsReserved(" Configured "));
        Assert.True(CategoryCatalog.IsReserved("Tracking"));
        Assert.False(CategoryCatalog.IsReserved("School"));
        Assert.Equal(0, CategoryCatalog.GetOrder("ADULT"));
        Assert.Equal(CategoryCatalog.PredefinedKeys.Count, CategoryCatalog.GetOrder("School"));
        Assert.All(CategoryCatalog.RecommendedKeys, key => Assert.True(CategoryCatalog.IsRecommended(key)));
        Assert.False(CategoryCatalog.IsRecommended("social"));

        UiStrings.Apply("en-GB");
        Assert.Equal("Gambling", CategoryCatalog.GetDisplayName("gambling"));
    }

    // An installed interface offers the categories added by an update from the settings built
    // into it, so they must list every predefined category, with its lists.
    [Fact]
    public void ShippedSettings_ListEveryPredefinedCategory()
    {
        using var stream = ShippedSettings.Open();
        Assert.NotNull(stream);
        var options = new ConfigurationBuilder()
            .AddJsonStream(stream)
            .Build()
            .GetSection(ProtectionOptions.SectionName)
            .Get<ProtectionOptions>()!;

        Assert.All(CategoryCatalog.PredefinedKeys, key => Assert.NotEmpty(options.CategoryLists[key].Urls));
    }

    [Fact]
    public void DisplayTime_DescribesRecentBlocksRelatively()
    {
        UiStrings.Apply("it-IT");
        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var italian = CultureInfo.GetCultureInfo("it-IT");

        Assert.Equal("adesso", DisplayTime.Relative(now.AddSeconds(-20), now));
        Assert.Equal("5 min fa", DisplayTime.Relative(now.AddMinutes(-5), now));
        Assert.Equal("3 h fa", DisplayTime.Relative(now.AddHours(-3), now));
        var older = now.AddDays(-2);
        Assert.Equal(older.ToLocalTime().ToString("g", italian), DisplayTime.Relative(older, now));
        Assert.Equal(older.ToLocalTime().ToString("f", italian), DisplayTime.Long(older));

        UiStrings.Apply("en-GB");
        Assert.Equal("5 min ago", DisplayTime.Relative(now.AddMinutes(-5), now));
    }

    [Fact]
    public void UserPreferences_SurviveMissingOrDamagedFiles()
    {
        using var directory = new TemporaryDirectory();
        var preferences = new UserPreferences(directory.Combine(Path.Combine("profile", "ui.json")));
        Assert.Null(preferences.ReadLanguage());
        Assert.Null(preferences.ReadTheme());

        preferences.SaveLanguage("fr-FR");
        Assert.Equal("fr-FR", preferences.ReadLanguage());
        Assert.False(File.Exists(preferences.Path + ".tmp"));
        // Each preference is saved without losing the others.
        preferences.SaveTheme("Dark");
        Assert.Equal("Dark", preferences.ReadTheme());
        Assert.Equal("fr-FR", preferences.ReadLanguage());

        foreach (var content in new[]
                 {
                     "{ broken", "[]", "{\"Language\": 3, \"Theme\": 3}",
                     "{\"Language\": \"it-IT\", \"Language\": \"fr-FR\"}"
                 })
        {
            File.WriteAllText(preferences.Path, content);
            Assert.Null(preferences.ReadLanguage());
            Assert.Null(preferences.ReadTheme());
        }
        // A damaged file gives way to the next preference saved.
        preferences.SaveTheme("Light");
        Assert.Equal("Light", preferences.ReadTheme());
        Assert.EndsWith(Path.Combine("ParentalControl", "ui-preferences.json"), UserPreferences.DefaultPath);
    }

    [Fact]
    public void SettingsSnapshot_MatchesCategoriesByIdentityAndSitesWithoutCase()
    {
        var saved = new SettingsSnapshot(
            new Dictionary<string, string> { ["A"] = "1", ["B"] = "2" },
            [new CategorySnapshot(1, "adult", false, "u", false), new CategorySnapshot(2, "School", true, "u", false)],
            ["Example.com", "old.example"],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["S-1-5-21-1"] = "Mamma" });
        var current = new SettingsSnapshot(
            new Dictionary<string, string> { ["A"] = "1", ["B"] = "3", ["C"] = "new" },
            [new CategorySnapshot(1, "adult", false, "u", true), new CategorySnapshot(3, "Homework", true, "u", false)],
            ["example.COM", "new.example"],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["S-1-5-21-2"] = "Papà" });

        var changes = SettingsSnapshot.Compare(saved, current);

        Assert.Equal(
            new[]
            {
                new SettingsChange(SettingsChangeKind.Field, "B"),
                new SettingsChange(SettingsChangeKind.Field, "C"),
                new SettingsChange(SettingsChangeKind.Category, "adult"),
                new SettingsChange(SettingsChangeKind.Category, "Homework"),
                new SettingsChange(SettingsChangeKind.Category, "School"),
                new SettingsChange(SettingsChangeKind.Site, "new.example"),
                new SettingsChange(SettingsChangeKind.Site, "old.example"),
                new SettingsChange(SettingsChangeKind.User, "Papà"),
                new SettingsChange(SettingsChangeKind.User, "Mamma")
            },
            changes);
        Assert.Empty(SettingsSnapshot.Compare(current, current));
        Assert.Empty(SettingsSnapshot.Compare(SettingsSnapshot.Empty, SettingsSnapshot.Empty));
    }

    [Fact]
    public async Task RelayCommand_PassesTheParameterAndFollowsCanExecute()
    {
        object? received = null;
        var allowed = false;
        var raised = 0;
        var command = new RelayCommand(
            parameter =>
            {
                received = parameter;
                return Task.CompletedTask;
            },
            canExecute: () => allowed);
        command.CanExecuteChanged += (_, _) => raised++;

        Assert.False(command.CanExecute(null));
        allowed = true;
        command.RaiseCanExecuteChanged();
        Assert.True(command.CanExecute(null));

        await command.ExecuteAsync("site.example");

        Assert.Equal("site.example", received);
        // Once on request, then when the run starts and when it ends.
        Assert.Equal(3, raised);
    }
}
