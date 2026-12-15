using System.Text;
using ParentalControl.Launcher;

namespace ParentalControl.Tests;

public sealed class PackageFolderTests
{
    private static readonly DateTime Unpacked = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static readonly Dictionary<string, string> Release = new()
    {
        ["ParentalControl.UI.WPF.exe"] = "interface",
        ["ParentalControl.exe"] = "cli",
        ["appsettings.json"] = "{ \"ParentalControl\": {} }",
        ["Localization/Locales/it-IT.json"] = "{ \"Language\": \"Lingua\" }"
    };

    [Fact]
    public void Prepare_UnpacksThePackageOnceAndReturnsTheInterface()
    {
        using var directory = new TemporaryDirectory();
        var package = new PackageFolder(directory.Path, new FakePackage("build-2", Release));

        var interfacePath = package.Prepare();

        var folder = directory.Combine("build-2");
        Assert.Equal(Path.Combine(folder, "ParentalControl.UI.WPF.exe"), interfacePath);
        Assert.All(Release, file => Assert.Equal(file.Value, File.ReadAllText(Path.Combine(folder, file.Key))));
        Assert.Empty(Directory.GetFiles(folder, "*.partial", SearchOption.AllDirectories));

        // A later start finds every file in place and writes none of them.
        var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
        foreach (var file in files)
        {
            File.SetLastWriteTimeUtc(file, Unpacked);
        }
        Assert.Equal(interfacePath, package.Prepare());
        Assert.All(files, file => Assert.Equal(Unpacked, File.GetLastWriteTimeUtc(file)));
    }

    [Fact]
    public void Prepare_RestoresMissingOrDifferentFilesButKeepsTheSettings()
    {
        using var directory = new TemporaryDirectory();
        var files = new Dictionary<string, string>(Release) { ["Assets/large.bin"] = new string('x', 200_000) };
        var package = new PackageFolder(directory.Path, new FakePackage("build-2", files));
        var interfacePath = package.Prepare();
        var folder = Path.GetDirectoryName(interfacePath)!;
        var cli = Path.Combine(folder, "ParentalControl.exe");
        var large = Path.Combine(folder, "Assets", "large.bin");
        var locale = Path.Combine(folder, "Localization", "Locales", "it-IT.json");
        File.Delete(locale);
        File.WriteAllText(interfacePath, "damaged");
        // Other programs of the same size: the interface would run the CLI as administrator.
        File.WriteAllText(cli, "CLI");
        File.WriteAllText(large, new string('x', 199_999) + "y");
        // Edited from the interface before the protection is installed.
        const string edited = "{ \"ParentalControl\": { \"RefreshIntervalMinutes\": 30 } }";
        File.WriteAllText(Path.Combine(folder, "appsettings.json"), edited);

        package.Prepare();

        Assert.Equal(Release["Localization/Locales/it-IT.json"], File.ReadAllText(locale));
        Assert.Equal("interface", File.ReadAllText(interfacePath));
        Assert.Equal("cli", File.ReadAllText(cli));
        Assert.Equal(files["Assets/large.bin"], File.ReadAllText(large));
        Assert.Equal(edited, File.ReadAllText(Path.Combine(folder, "appsettings.json")));
    }

    [Fact]
    public void Prepare_RemovesOlderBuildsUnlessTheirInterfaceIsOpen()
    {
        using var directory = new TemporaryDirectory();
        var older = Directory.CreateDirectory(directory.Combine("build-1")).FullName;
        File.WriteAllText(Path.Combine(older, "ParentalControl.UI.WPF.exe"), "interface");
        File.WriteAllText(Path.Combine(older, "ParentalControl.exe"), "cli");
        var running = Directory.CreateDirectory(directory.Combine("build-0")).FullName;
        var runningInterface = Path.Combine(running, "ParentalControl.UI.WPF.exe");
        File.WriteAllText(runningInterface, "interface");
        File.WriteAllText(Path.Combine(running, "ParentalControl.exe"), "cli");
        var package = new PackageFolder(directory.Path, new FakePackage("build-2", Release));

        using (File.Open(runningInterface, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            package.Prepare();
        }

        Assert.False(Directory.Exists(older));
        // The open interface keeps its whole folder, CLI included, until a later start.
        Assert.True(File.Exists(Path.Combine(running, "ParentalControl.exe")));
        package.Prepare();
        Assert.False(Directory.Exists(running));
        Assert.True(File.Exists(directory.Combine(Path.Combine("build-2", "ParentalControl.UI.WPF.exe"))));
    }

    [Fact]
    public void Prepare_RejectsAPackageWithoutTheInterfaceOrWithFilesOutsideItsFolder()
    {
        using var directory = new TemporaryDirectory();
        var root = directory.Combine("Package");
        var withoutInterface = new Dictionary<string, string> { ["ParentalControl.exe"] = "cli" };
        var escaping = new Dictionary<string, string>(Release) { ["../outside.txt"] = "content" };

        Assert.Throws<InvalidDataException>(new PackageFolder(root, new FakePackage("build-2", withoutInterface)).Prepare);
        Assert.Throws<InvalidDataException>(new PackageFolder(root, new FakePackage("build-2", escaping)).Prepare);
        Assert.False(File.Exists(Path.Combine(root, "outside.txt")));
    }

    [Fact]
    public void EmbeddedPackage_ReadsTheResourcesNamedAfterThePackageFiles()
    {
        var assembly = typeof(PackageFolderTests).Assembly;
        var package = new EmbeddedPackage(assembly);

        Assert.Equal(assembly.ManifestModule.ModuleVersionId.ToString("N"), package.Id);
        Assert.Equal(
            new[] { "Localization/Locales/xx-XX.json", "appsettings.json" },
            package.Files.Order(StringComparer.Ordinal));
        using (var reader = new StreamReader(package.Open("Localization/Locales/xx-XX.json")))
        {
            Assert.Contains("\"Test\"", reader.ReadToEnd());
        }

        // Without the interface there is nothing to start.
        using var directory = new TemporaryDirectory();
        Assert.Throws<InvalidDataException>(new PackageFolder(directory.Path, package).Prepare);
        // A launcher built without a package carries none.
        Assert.Empty(new EmbeddedPackage(typeof(PackageFolder).Assembly).Files);
    }

    private sealed class FakePackage(string id, IReadOnlyDictionary<string, string> files) : IPackageContent
    {
        public string Id => id;

        public IReadOnlyCollection<string> Files => files.Keys.ToArray();

        public Stream Open(string file)
        {
            return new MemoryStream(Encoding.UTF8.GetBytes(files[file]));
        }
    }
}
