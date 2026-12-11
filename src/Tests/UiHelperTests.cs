using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Data;
using Microsoft.Extensions.Configuration;
using ParentalControl.Configuration;
using ParentalControl.UI.WPF;
using ParentalControl.UI.WPF.Localization;

namespace ParentalControl.Tests;

public sealed class UiHelperTests
{
    private static readonly Regex DynamicResourceRegex = new(@"\{DynamicResource\s+([\w.]+)\}", RegexOptions.CultureInvariant);
    private static readonly Regex LookupCallRegex = new(@"(?:UiStrings\.Get|\bFormat)\([^;]*", RegexOptions.CultureInvariant);
    private static readonly Regex KeyLiteralRegex = new(@"""([A-Z][A-Za-z]+(?:\.[A-Za-z0-9]+)?)""", RegexOptions.CultureInvariant);

    [Theory]
    [InlineData(1, "1", true)]
    [InlineData(2, "1", false)]
    [InlineData(1, "first", false)]
    public void PageIndexConverter_SelectsTheButtonAndPageOfTheCurrentIndex(int page, string parameter, bool selected)
    {
        var converter = new PageIndexConverter();

        Assert.Equal(selected, converter.Convert(page, typeof(bool?), parameter, CultureInfo.InvariantCulture));
        Assert.Equal(
            selected ? Visibility.Visible : Visibility.Collapsed,
            converter.Convert(page, typeof(Visibility), parameter, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void PageIndexConverter_OnlyACheckedButtonSelectsAPage()
    {
        var converter = new PageIndexConverter();

        Assert.Equal(3, converter.ConvertBack(true, typeof(int), "3", CultureInfo.InvariantCulture));
        Assert.Same(Binding.DoNothing, converter.ConvertBack(false, typeof(int), "3", CultureInfo.InvariantCulture));
        Assert.Same(Binding.DoNothing, converter.ConvertBack(true, typeof(int), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void VisibilityConverter_ShowsValuesThatAreSet()
    {
        var converter = new VisibilityConverter();
        var cases = new (object? Value, bool Visible)[]
        {
            (null, false), (true, true), (false, false), ("", false), ("text", true),
            (0, false), (3, true), (Array.Empty<string>(), false), (new[] { "site" }, true), (new object(), true)
        };

        foreach (var (value, visible) in cases)
        {
            Assert.Equal(
                visible ? Visibility.Visible : Visibility.Collapsed,
                converter.Convert(value, typeof(Visibility), null, CultureInfo.InvariantCulture));
            Assert.Equal(
                visible ? Visibility.Collapsed : Visibility.Visible,
                converter.Convert(value, typeof(Visibility), "invert", CultureInfo.InvariantCulture));
        }
        Assert.Throws<NotSupportedException>(() =>
            converter.ConvertBack(Visibility.Visible, typeof(bool), null, CultureInfo.InvariantCulture));
    }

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

        UiStrings.Apply("en-US");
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

        UiStrings.Apply("en-US");
        Assert.Equal("5 min ago", DisplayTime.Relative(now.AddMinutes(-5), now));
    }

    [Fact]
    public void UserPreferences_SurviveMissingOrDamagedFiles()
    {
        using var directory = new TemporaryDirectory();
        var preferences = new UserPreferences(directory.Combine(Path.Combine("profile", "ui.json")));
        Assert.Null(preferences.ReadLanguage());

        preferences.SaveLanguage("fr-FR");
        Assert.Equal("fr-FR", preferences.ReadLanguage());
        Assert.False(File.Exists(preferences.Path + ".tmp"));

        foreach (var content in new[] { "{ broken", "[]", "{\"Language\": 3}" })
        {
            File.WriteAllText(preferences.Path, content);
            Assert.Null(preferences.ReadLanguage());
        }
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

    [Fact]
    public void IconText_IsHiddenFromAssistiveTechnologies()
    {
        bool? isControl = null;
        bool? isContent = null;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var peer = UIElementAutomationPeer.CreatePeerForElement(new IconText { Text = "\uEA18" });
                isControl = peer.IsControlElement();
                isContent = peer.IsContentElement();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
        Assert.False(isControl);
        Assert.False(isContent);
    }

    // A missing translation shows the raw key in the interface: every key used by the XAML or
    // the view model must exist, with a text, in all four languages.
    [Fact]
    public void Locales_DefineEveryKeyTheInterfaceUses()
    {
        var sourceDirectory = Path.Combine(FindRepositoryRoot(), "src", "UI.WPF");
        var locales = Directory
            .GetFiles(Path.Combine(sourceDirectory, "Localization", "Locales"), "*.json")
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path), ReadLocale);
        Assert.Equal(new[] { "en-US", "es-ES", "fr-FR", "it-IT" }, locales.Keys.Order(StringComparer.Ordinal));
        var italian = locales["it-IT"];
        foreach (var (culture, texts) in locales)
        {
            var different = new HashSet<string>(italian.Keys, StringComparer.Ordinal);
            different.SymmetricExceptWith(texts.Keys);
            Assert.True(different.Count == 0, $"{culture} keys differ: {string.Join(", ", different)}");
            Assert.All(texts, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Value), $"{culture}: {entry.Key}"));
            // Saved with the wrong encoding, accented letters turn into question marks.
            Assert.All(texts, entry => Assert.DoesNotMatch(@"\p{L}\?\p{L}|\uFFFD", entry.Value));
        }

        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in SourceFiles(sourceDirectory, "*.xaml"))
        {
            foreach (Match match in DynamicResourceRegex.Matches(File.ReadAllText(file)))
            {
                used.Add(match.Groups[1].Value);
            }
        }
        foreach (var file in SourceFiles(sourceDirectory, "*.cs"))
        {
            foreach (Match call in LookupCallRegex.Matches(File.ReadAllText(file)))
            {
                foreach (Match literal in KeyLiteralRegex.Matches(call.Value))
                {
                    used.Add(literal.Groups[1].Value);
                }
            }
        }
        // Keys composed at run time.
        foreach (var state in Enum.GetValues<ProtectionState>())
        {
            used.Add($"State{state}Title");
            if (state != ProtectionState.Protected)
            {
                used.Add($"State{state}Description");
            }
        }
        foreach (var key in CategoryCatalog.PredefinedKeys)
        {
            used.Add($"CategoryName.{key}");
            used.Add($"CategoryDescription.{key}");
        }
        used.Add("CategoryName.configured");
        foreach (var field in new[]
                 {
                     "RefreshIntervalText", "UpstreamDns", "DatabasePath", "BackupDirectory", "BackupCountText",
                     "UserFilterMode", "SitesForEveryone", "LockBrowsers"
                 })
        {
            used.Add($"Field.{field}");
        }
        foreach (var period in new[] { "24h", "7d", "30d", "custom" })
        {
            used.Add($"Period.{period}");
        }

        var missing = used.Where(key => !italian.ContainsKey(key)).Order(StringComparer.Ordinal).ToArray();
        Assert.True(missing.Length == 0, $"Missing keys: {string.Join(", ", missing)}");
    }

    private static Dictionary<string, string> ReadLocale(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement
            .EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.GetString() ?? "");
    }

    private static IEnumerable<string> SourceFiles(string directory, string pattern)
    {
        var separator = Path.DirectorySeparatorChar;
        return Directory.GetFiles(directory, pattern, SearchOption.AllDirectories)
            .Where(path =>
                !path.Contains($"{separator}obj{separator}", StringComparison.OrdinalIgnoreCase) &&
                !path.Contains($"{separator}bin{separator}", StringComparison.OrdinalIgnoreCase));
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ParentalControl.slnx")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName
               ?? throw new DirectoryNotFoundException("Could not locate the ParentalControl repository root.");
    }
}
