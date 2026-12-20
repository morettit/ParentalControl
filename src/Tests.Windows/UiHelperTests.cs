using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Data;
using System.Xml.Linq;
using ParentalControl.UI;
using ParentalControl.UI.WPF;
using Controls = System.Windows.Controls;

namespace ParentalControl.Tests;

public sealed class UiHelperTests
{
    private static readonly Regex DynamicResourceRegex = new(@"\{DynamicResource\s+([\w.]+)\}", RegexOptions.CultureInvariant);
    private static readonly Regex LookupCallRegex = new(@"(?:UiStrings\.Get|\bFormat)\([^;]*", RegexOptions.CultureInvariant);
    private static readonly Regex KeyLiteralRegex = new(@"""([A-Z][A-Za-z]+(?:\.[A-Za-z0-9]+)?)""", RegexOptions.CultureInvariant);

    // Text needs 4.5:1 on its backgrounds; borders, icons and focus indicators 3:1 (WCAG AA).
    private static readonly (string Foreground, string Background, double Minimum)[] ThemeContrasts =
    [
        ("TextBrush", "CanvasBrush", 4.5),
        ("TextBrush", "SidebarBrush", 4.5),
        ("TextBrush", "SurfaceBrush", 4.5),
        ("TextBrush", "SubtleBrush", 4.5),
        ("TextBrush", "HoverBrush", 4.5),
        ("TextBrush", "AccentSubtleBrush", 4.5),
        ("TextBrush", "SuccessSubtleBrush", 4.5),
        ("TextBrush", "WarningSubtleBrush", 4.5),
        ("TextBrush", "ErrorSubtleBrush", 4.5),
        ("MutedBrush", "CanvasBrush", 4.5),
        ("MutedBrush", "SurfaceBrush", 4.5),
        ("MutedBrush", "SubtleBrush", 4.5),
        ("AccentStrongBrush", "CanvasBrush", 4.5),
        ("AccentStrongBrush", "SurfaceBrush", 4.5),
        ("OnAccentBrush", "AccentBrush", 4.5),
        ("OnAccentBrush", "AccentStrongBrush", 4.5),
        ("OnAccentBrush", "AccentPressedBrush", 4.5),
        ("ErrorBrush", "SurfaceBrush", 4.5),
        ("ErrorBrush", "ErrorSubtleBrush", 4.5),
        ("InputBorderBrush", "SurfaceBrush", 3),
        ("ToggleOffBrush", "SurfaceBrush", 3),
        ("AccentBrush", "SurfaceBrush", 3),
        ("SuccessBrush", "SuccessSubtleBrush", 3),
        ("WarningBrush", "WarningSubtleBrush", 3)
    ];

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

    // WPF builds a template only when a control first uses it: a mistake in the styles of the
    // pop-ups, which the screenshots never show, would otherwise surface in use.
    [Fact]
    public void Styles_BuildTheTemplatesOfPopupsAndInputs()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var styles = (ResourceDictionary)System.Windows.Application.LoadComponent(
                    new Uri("/ParentalControl.UI.WPF;component/Styles.xaml", UriKind.Relative));
                // The text fields get their own cut, copy and paste menu, one each, made of the
                // plain types that the implicit styles reach.
                var menus = new Controls.Control[] { new Controls.TextBox(), new Controls.Primitives.DatePickerTextBox() }
                    .Select(field =>
                    {
                        field.Resources.MergedDictionaries.Add(styles);
                        field.Style = (Style)styles[field.GetType()];
                        return field.ContextMenu;
                    })
                    .ToArray();
                Assert.All(menus, menu => Assert.Equal(typeof(Controls.ContextMenu), menu?.GetType()));
                Assert.NotSame(menus[0], menus[1]);
                var editMenu = menus[0]!;
                Assert.All(editMenu.Items.Cast<object>(), item => Assert.Equal(typeof(Controls.MenuItem), item.GetType()));

                var controls = new (Controls.Control Control, object StyleKey)[]
                {
                    (new Controls.ToolTip { Content = "Ctrl+S" }, typeof(Controls.ToolTip)),
                    (editMenu, typeof(Controls.ContextMenu)),
                    ((Controls.MenuItem)editMenu.Items[0]!, typeof(Controls.MenuItem)),
                    (new Controls.Primitives.ScrollBar(), typeof(Controls.Primitives.ScrollBar)),
                    (new Controls.DatePicker(), typeof(Controls.DatePicker)),
                    (new Controls.Calendar(), "PopupCalendar")
                };
                foreach (var (control, styleKey) in controls)
                {
                    control.Style = (Style)styles[styleKey];
                    Assert.True(control.ApplyTemplate(), control.GetType().Name);
                    control.Measure(new Size(400, 400));
                }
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
        var coreDirectory = Path.Combine(FindRepositoryRoot(), "src", "UI.Core");
        var locales = Directory
            .GetFiles(Path.Combine(coreDirectory, "Localization", "Locales"), "*.json")
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path), ReadLocale);
        Assert.Equal(new[] { "en-GB", "es-ES", "fr-FR", "it-IT" }, locales.Keys.Order(StringComparer.Ordinal));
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
        foreach (var file in SourceFiles(sourceDirectory, "*.cs").Concat(SourceFiles(coreDirectory, "*.cs")))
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
        foreach (var theme in Enum.GetNames<ThemeChoice>())
        {
            used.Add($"Theme.{theme}");
        }
        // The resources of the XAML dictionaries, such as the theme colours, are not texts.
        used.ExceptWith(ReadResources(Path.Combine(sourceDirectory, "Themes", "Light.xaml")).Keys);
        used.ExceptWith(ReadResources(Path.Combine(sourceDirectory, "Styles.xaml")).Keys);

        var missing = used.Where(key => !italian.ContainsKey(key)).Order(StringComparer.Ordinal).ToArray();
        Assert.True(missing.Length == 0, $"Missing keys: {string.Join(", ", missing)}");
    }

    // The styles reach the colours through DynamicResource, which fails silently: both themes
    // must define the same colours, and keep the text and the controls readable.
    [Fact]
    public void Themes_DefineTheSameColoursWithReadableContrast()
    {
        var sourceDirectory = Path.Combine(FindRepositoryRoot(), "src", "UI.WPF");
        var themes = new[] { "Light", "Dark" }.ToDictionary(
            name => name,
            name => ReadResources(Path.Combine(sourceDirectory, "Themes", $"{name}.xaml")));
        Assert.Equal(
            themes["Light"].Keys.Order(StringComparer.Ordinal),
            themes["Dark"].Keys.Order(StringComparer.Ordinal));

        foreach (var (name, colours) in themes)
        {
            foreach (var (foreground, background, minimum) in ThemeContrasts)
            {
                var contrast = Contrast(colours[foreground], colours[background]);
                Assert.True(contrast >= minimum, $"{name}: {foreground} on {background} is {contrast:0.00}:1");
            }
        }
    }

    // Keys of a XAML resource dictionary, with the colour of each brush.
    private static Dictionary<string, string> ReadResources(string path)
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        return XDocument.Load(path).Root!
            .Elements()
            .Where(element => element.Attribute(xaml + "Key") is not null)
            .ToDictionary(
                element => element.Attribute(xaml + "Key")!.Value,
                element => element.Attribute("Color")?.Value ?? element.Value);
    }

    private static double Contrast(string foreground, string background)
    {
        var first = Luminance(foreground);
        var second = Luminance(background);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    // Relative luminance of a #RRGGBB colour, as defined by WCAG.
    private static double Luminance(string colour)
    {
        var channels = new[] { 1, 3, 5 }
            .Select(start => Convert.ToInt32(colour.Substring(start, 2), 16) / 255.0)
            .Select(value => value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4))
            .ToArray();
        return 0.2126 * channels[0] + 0.7152 * channels[1] + 0.0722 * channels[2];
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
