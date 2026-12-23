using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ParentalControl.Tests.Avalonia;

// The XAML of Avalonia reaches its colours and texts through DynamicResource, which fails without
// a word: the themes must keep the colours of WPF, whose contrast its tests check, and every text
// must exist in the four languages.
public sealed partial class ResourceTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Themes_HaveTheColoursOfWpf(string theme)
    {
        var avalonia = XDocument.Load(Path.Combine(RepositoryRoot(), "src", "UI.Avalonia", "Themes.axaml"))
            .Descendants()
            .Single(element => element.Name.LocalName == "ResourceDictionary" && (string?)element.Attribute(Xaml + "Key") == theme)
            .Elements()
            .ToDictionary(element => (string)element.Attribute(Xaml + "Key")!, Colour);
        var wpf = XDocument.Load(Path.Combine(RepositoryRoot(), "src", "UI.WPF", "Themes", theme + ".xaml"))
            .Root!
            .Elements()
            .Where(element => element.Name.LocalName == "SolidColorBrush")
            .ToDictionary(element => (string)element.Attribute(Xaml + "Key")!, Colour);

        Assert.Equal(wpf.OrderBy(entry => entry.Key, StringComparer.Ordinal), avalonia.OrderBy(entry => entry.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void Locales_DefineEveryTextTheAvaloniaInterfaceUses()
    {
        var source = Path.Combine(RepositoryRoot(), "src", "UI.Avalonia");
        var defined = XDocument.Load(Path.Combine(source, "Themes.axaml"))
            .Descendants()
            .Select(element => (string?)element.Attribute(Xaml + "Key"))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var used = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in SourceFiles(source, "*.axaml"))
        {
            used.UnionWith(DynamicResource().Matches(File.ReadAllText(file)).Select(match => match.Groups[1].Value));
        }
        foreach (var file in SourceFiles(source, "*.cs"))
        {
            used.UnionWith(TextLookup().Matches(File.ReadAllText(file)).Select(match => match.Groups[1].Value));
        }
        used.ExceptWith(defined);

        using var italian = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(RepositoryRoot(), "src", "UI.Core", "Localization", "Locales", "it-IT.json")));
        var missing = used.Where(key => !italian.RootElement.TryGetProperty(key, out _)).ToArray();
        Assert.True(used.Count > 100, $"Only {used.Count} texts found.");
        Assert.True(missing.Length == 0, $"Missing texts: {string.Join(", ", missing)}");
    }

    // A brush as its colour, with the opacity when it has one.
    private static string Colour(XElement brush)
    {
        return $"{(string?)brush.Attribute("Color")} {(string?)brush.Attribute("Opacity") ?? "1"}";
    }

    private static IEnumerable<string> SourceFiles(string directory, string pattern)
    {
        var separator = Path.DirectorySeparatorChar;
        return Directory.GetFiles(directory, pattern, SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{separator}obj{separator}", StringComparison.Ordinal) &&
                           !path.Contains($"{separator}bin{separator}", StringComparison.Ordinal));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ParentalControl.slnx")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName
               ?? throw new DirectoryNotFoundException("Could not locate the ParentalControl repository root.");
    }

    [GeneratedRegex(@"\{DynamicResource\s+([\w.]+)\}")]
    private static partial Regex DynamicResource();

    [GeneratedRegex(@"UiStrings\.(?:Get|Format)\(\s*""([\w.]+)""")]
    private static partial Regex TextLookup();
}
