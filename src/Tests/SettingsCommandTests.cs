using System.Text;
using ParentalControl.Application;
using ParentalControl.Management;

namespace ParentalControl.Tests;

// --save-settings runs with administrator rights on a file prepared by the interface.
[Collection(ConsoleCollection.Name)]
public sealed class SettingsCommandTests
{
    private const string Saved = """{ "ParentalControl": { "RefreshIntervalMinutes": 30 } }""";

    [Fact]
    public async Task SaveSettings_ReplacesTheSettingsReadByTheCaller()
    {
        using var directory = new TemporaryDirectory();
        var settings = directory.Combine("appsettings.json");
        File.WriteAllText(settings, """{ "ParentalControl": {} }""");
        var expected = FileSettingsWriter.ComputeSha256(settings);
        var source = directory.Combine("edited.json");
        // Saved with a byte order mark by some editors.
        File.WriteAllText(source, Saved, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var (exitCodes, output, error) = await TestConsole.CaptureAsync(async () =>
            [await SettingsCommand.SaveAsync(["--save-settings", source, "--expected-sha256", expected.ToLowerInvariant()], settings, privileged: true)]);

        Assert.Equal([0], exitCodes);
        Assert.Equal("", error);
        Assert.Equal($"Settings saved: {settings}", output.Trim());
        Assert.Equal(Encoding.UTF8.GetBytes(Saved), File.ReadAllBytes(settings));
        Assert.Equal("""{ "ParentalControl": {} }""", File.ReadAllText(Assert.Single(Directory.GetFiles(directory.Path, "appsettings.json.backup-*"))));
        Assert.False(File.Exists(settings + ".tmp"));
        // Every user's interface reads the settings; only administrators change them.
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead,
                File.GetUnixFileMode(settings));
        }
    }

    [Fact]
    public async Task SaveSettings_CreatesTheSettingsOnlyWhenTheCallerFoundNone()
    {
        using var directory = new TemporaryDirectory();
        var settings = directory.Combine("appsettings.json");
        var source = directory.Combine("edited.json");
        File.WriteAllText(source, Saved);

        var (exitCodes, _, _) = await TestConsole.CaptureAsync(async () =>
            [await SettingsCommand.SaveAsync(["--save-settings", source, "--expected-sha256", ""], settings, privileged: true)]);

        Assert.Equal([0], exitCodes);
        Assert.Equal(Saved, File.ReadAllText(settings));
    }

    [Fact]
    public async Task SaveSettings_KeepsSettingsChangedAfterTheCallerReadThem()
    {
        using var directory = new TemporaryDirectory();
        var settings = directory.Combine("appsettings.json");
        File.WriteAllText(settings, """{ "ParentalControl": {} }""");
        var source = directory.Combine("edited.json");
        File.WriteAllText(source, Saved);

        var (exitCodes, _, error) = await TestConsole.CaptureAsync(async () =>
        [
            await SettingsCommand.SaveAsync(["--save-settings", source, "--expected-sha256", ""], settings, privileged: true),
            await SettingsCommand.SaveAsync(["--save-settings", source, "--expected-sha256", new string('0', 64)], settings, privileged: true)
        ]);

        Assert.Equal([3, 3], exitCodes);
        Assert.Contains("changed after it was read", error);
        Assert.Equal("""{ "ParentalControl": {} }""", File.ReadAllText(settings));
        Assert.Empty(Directory.GetFiles(directory.Path, "appsettings.json.backup-*"));
    }

    [Theory]
    [InlineData("""{ "ParentalControl": { "UpstreamDns": private-value } }""", "not valid JSON (line 1)")]
    [InlineData("""{ "Other": { "UpstreamDns": "private-value" } }""", "no ParentalControl object")]
    [InlineData("""[ { "ParentalControl": { "UpstreamDns": "private-value" } } ]""", "no ParentalControl object")]
    [InlineData("""{ "ParentalControl": "private-value" }""", "no ParentalControl object")]
    [InlineData("""{ "ParentalControl": { "RefreshIntervalMinutes": "private-value" } }""", "wrong type")]
    [InlineData("""{ "ParentalControl": { "UpstreamDns": "private-value", "UpstreamDns": "1.1.1.1" } }""", "appears twice")]
    public async Task SaveSettings_RejectsWhatTheServiceCouldNotReadWithoutQuotingIt(string content, string problem)
    {
        using var directory = new TemporaryDirectory();
        var settings = directory.Combine("appsettings.json");
        File.WriteAllText(settings, "{}");
        var source = directory.Combine("edited.json");
        File.WriteAllText(source, content);

        var (exitCodes, output, error) = await TestConsole.CaptureAsync(async () =>
            [await SettingsCommand.SaveAsync(["--save-settings", source, "--expected-sha256", FileSettingsWriter.ComputeSha256(settings)], settings, privileged: true)]);

        Assert.Equal([2], exitCodes);
        Assert.Contains(problem, error);
        Assert.DoesNotContain("private-value", output + error);
        Assert.Equal("{}", File.ReadAllText(settings));
    }

    [Fact]
    public async Task SaveSettings_RejectsFilesLargerThanAnySettings()
    {
        using var directory = new TemporaryDirectory();
        var settings = directory.Combine("appsettings.json");
        var source = directory.Combine("edited.json");
        File.WriteAllText(source, Saved + new string(' ', SettingsCommand.MaxFileSize));

        var (exitCodes, _, error) = await TestConsole.CaptureAsync(async () =>
            [await SettingsCommand.SaveAsync(["--save-settings", source, "--expected-sha256", ""], settings, privileged: true)]);

        Assert.Equal([2], exitCodes);
        Assert.Contains($"larger than {SettingsCommand.MaxFileSize} bytes", error);
        Assert.False(File.Exists(settings));
    }

    // Through a link the elevated CLI could read a file that the user cannot.
    [OSFact("linux", "macos")]
    public async Task SaveSettings_RejectsALink()
    {
        using var directory = new TemporaryDirectory();
        var settings = directory.Combine("appsettings.json");
        var target = directory.Combine("edited.json");
        File.WriteAllText(target, Saved);
        var link = directory.Combine("link.json");
        File.CreateSymbolicLink(link, target);

        var (exitCodes, _, error) = await TestConsole.CaptureAsync(async () =>
            [await SettingsCommand.SaveAsync(["--save-settings", link, "--expected-sha256", ""], settings, privileged: true)]);

        Assert.Equal([2], exitCodes);
        Assert.Contains("is a link", error);
        Assert.False(File.Exists(settings));
    }

    [Fact]
    public async Task SaveSettings_NeedsBothFilesAndAdministratorRights()
    {
        using var directory = new TemporaryDirectory();
        var settings = directory.Combine("appsettings.json");
        var source = directory.Combine("edited.json");
        File.WriteAllText(source, Saved);

        var (exitCodes, _, error) = await TestConsole.CaptureAsync(async () =>
        [
            await SettingsCommand.SaveAsync(["--save-settings", source], settings, privileged: true),
            await SettingsCommand.SaveAsync(["--save-settings"], settings, privileged: true),
            await SettingsCommand.SaveAsync(["--save-settings", source, "--expected-sha256", ""], settings, privileged: false),
            await SettingsCommand.SaveAsync(["--save-settings", directory.Combine("missing.json"), "--expected-sha256", ""], settings, privileged: true)
        ]);

        Assert.Equal([2, 2, 5, 1], exitCodes);
        Assert.Contains("--save-settings <file> --expected-sha256", error);
        Assert.Contains("administrator rights", error);
        Assert.Contains("Could not read", error);
        Assert.False(File.Exists(settings));
    }
}
