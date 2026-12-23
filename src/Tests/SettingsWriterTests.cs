using System.Globalization;
using ParentalControl.Management;
using ParentalControl.UI;
using ParentalControl.UI.Localization;

namespace ParentalControl.Tests;

// Saving the settings (M19): directly on Windows, through the elevated CLI on Linux and macOS,
// where the settings belong to root and the interface never runs as root.
public sealed class SettingsWriterTests
{
    [Fact]
    public async Task ElevatedWriter_HandsAFileOfTheUserToTheElevatedCli()
    {
        using var directory = new TemporaryDirectory();
        var settings = directory.Combine("appsettings.json");
        File.WriteAllText(settings, "{}");
        var expected = FileSettingsWriter.ComputeSha256(settings);
        var cli = new FakeElevatedCli(0);

        Assert.True(await new ElevatedSettingsWriter(cli, () => directory.Path)
            .WriteAsync(settings, """{ "ParentalControl": {} }""", expected));

        var arguments = Assert.Single(cli.Calls);
        Assert.Equal("--save-settings", arguments[0]);
        Assert.Equal(["--expected-sha256", expected], arguments.Skip(2));
        Assert.StartsWith(directory.Path, arguments[1], StringComparison.Ordinal);
        Assert.Equal("""{ "ParentalControl": {} }""", cli.Contents[0]);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, cli.Modes[0]);
        }
        // The file of the user does not outlive the save.
        Assert.False(File.Exists(arguments[1]));
    }

    // The exit codes of --save-settings: 3 when the settings changed since they were loaded, 5
    // without administrator rights; null when the user cancels the authentication.
    [Fact]
    public async Task ElevatedWriter_TurnsTheExitCodesIntoTheErrorsOfASave()
    {
        using var directory = new TemporaryDirectory();
        var settings = directory.Combine("appsettings.json");

        Assert.False(await Write(directory, settings, null));
        await Assert.ThrowsAsync<SettingsChangedException>(() => Write(directory, settings, 3));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Write(directory, settings, 5));
        var failure = await Assert.ThrowsAsync<CliCommandException>(() => Write(directory, settings, 2));
        Assert.Equal("--save-settings", failure.Command);
        Assert.Equal(2, failure.ExitCode);
        Assert.Empty(Directory.GetFiles(directory.Path));
    }

    // Without a SHA-256 from the load the file is replaced whatever it holds, as on Windows.
    [Fact]
    public async Task ElevatedWriter_ExpectsTheCurrentFileWhenTheLoadCouldNotReadIt()
    {
        using var directory = new TemporaryDirectory();
        var settings = directory.Combine("appsettings.json");
        File.WriteAllText(settings, "{ }");
        var cli = new FakeElevatedCli(0);

        await new ElevatedSettingsWriter(cli, () => directory.Path).WriteAsync(settings, "{}", null);

        Assert.Equal(FileSettingsWriter.ComputeSha256(settings), cli.Calls[0][3]);
    }

    [Fact]
    public async Task DirectWriter_RefusesASettingsFileChangedSinceTheLoad()
    {
        using var directory = new TemporaryDirectory();
        var settings = directory.Combine("appsettings.json");
        File.WriteAllText(settings, "{ }");

        await Assert.ThrowsAsync<SettingsChangedException>(() =>
            DirectSettingsWriter.Instance.WriteAsync(settings, "{}", "0000"));
        Assert.True(await DirectSettingsWriter.Instance.WriteAsync(settings, "{}", FileSettingsWriter.ComputeSha256(settings)));
        Assert.Equal("{}", File.ReadAllText(settings));
        Assert.False(DirectSettingsWriter.Instance.RequiresElevation);
    }

    // The settings of root stay editable; saving asks an administrator to authenticate, and
    // cancelling keeps the changes for another attempt.
    [Fact]
    public async Task ViewModel_SavesTheSettingsOfRootThroughTheElevatedWriter()
    {
        using var harness = new ViewModelHarness { CanModify = false };
        var loaded = FileSettingsWriter.ComputeSha256(harness.SettingsPath);
        var writer = new FakeSettingsWriter { Saves = false };
        harness.SettingsWriter = writer;
        var viewModel = harness.Create();
        writer.ViewModel = viewModel;

        Assert.True(viewModel.CanEditSettings);
        Assert.False(viewModel.IsReadOnly);
        Assert.False(viewModel.CanRestartAsAdministrator);
        Assert.True(viewModel.SavingAsksAuthentication);
        Assert.Equal(UiStrings.Get("SavingAsksAuthentication"), viewModel.SavingAsksAuthenticationMessage);

        viewModel.RefreshIntervalText = "45";
        await viewModel.SaveSettingsCommand.ExecuteAsync(null);
        Assert.Equal(StatusKind.Warning, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("SaveCancelled"), viewModel.StatusText);
        Assert.True(viewModel.HasUnsavedChanges);
        Assert.True(viewModel.CanEditSettings);

        writer.Saves = true;
        await viewModel.SaveSettingsCommand.ExecuteAsync(null);
        await viewModel.PendingApplyConfirmation;
        Assert.False(viewModel.HasUnsavedChanges);
        Assert.Equal(45, harness.ReadSettings()["ParentalControl"]!["RefreshIntervalMinutes"]!.GetValue<int>());
        Assert.Equal([loaded, loaded], writer.ExpectedHashes);
        Assert.All(writer.Paths, path => Assert.Equal(harness.SettingsPath, path));
        // Editing was paused while the save waited.
        Assert.Equal([false, false], writer.CouldEditWhileSaving);
    }

    [Fact]
    public async Task ViewModel_ReloadsWhenTheElevatedSaveFindsTheSettingsChanged()
    {
        using var harness = new ViewModelHarness { CanModify = false };
        harness.SettingsWriter = new FakeSettingsWriter { Throws = true };
        var viewModel = harness.Create();

        viewModel.RefreshIntervalText = "45";
        await viewModel.SaveSettingsCommand.ExecuteAsync(null);

        Assert.Equal(StatusKind.Warning, viewModel.StatusKind);
        Assert.Equal(
            string.Format(CultureInfo.CurrentCulture, UiStrings.Get("SettingsChangedOutside"), harness.SettingsPath),
            viewModel.StatusText);
        Assert.Equal("60", viewModel.RefreshIntervalText);
        Assert.False(viewModel.HasUnsavedChanges);
    }

    // Windows: the installed settings that the user cannot change stay read-only.
    [Fact]
    public void ViewModel_KeepsTheDirectWriterReadOnlyWithoutRights()
    {
        using var harness = new ViewModelHarness { CanModify = false };
        var viewModel = harness.Create();

        Assert.True(viewModel.IsReadOnly);
        Assert.False(viewModel.CanEditSettings);
        Assert.False(viewModel.SavingAsksAuthentication);
    }

    private static Task<bool> Write(TemporaryDirectory directory, string settings, int? exitCode)
    {
        return new ElevatedSettingsWriter(new FakeElevatedCli(exitCode), () => directory.Path)
            .WriteAsync(settings, "{}", "");
    }

    // Answers with the exit code chosen by the test and keeps what the CLI would have read.
    private sealed class FakeElevatedCli(int? exitCode) : IElevatedCli
    {
        public List<IReadOnlyList<string>> Calls { get; } = [];
        public List<string> Contents { get; } = [];
        public List<UnixFileMode> Modes { get; } = [];

        public Task<CommandResult?> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            Calls.Add(arguments.ToArray());
            Contents.Add(File.ReadAllText(arguments[1]));
            if (!OperatingSystem.IsWindows())
            {
                Modes.Add(File.GetUnixFileMode(arguments[1]));
            }
            return Task.FromResult(exitCode is { } code ? new CommandResult(code, "", "") : null);
        }
    }

    // The elevated save of Linux and macOS, played by the test: it saves like the CLI does, or
    // the user cancels the authentication, or the CLI finds the settings changed.
    private sealed class FakeSettingsWriter : ISettingsWriter
    {
        public bool Saves { get; set; } = true;
        public bool Throws { get; set; }
        public List<string> Paths { get; } = [];
        public List<string?> ExpectedHashes { get; } = [];
        public List<bool> CouldEditWhileSaving { get; } = [];
        public MainViewModel? ViewModel { get; set; }

        public bool RequiresElevation => true;

        public Task<bool> WriteAsync(
            string settingsPath,
            string json,
            string? expectedSha256,
            CancellationToken cancellationToken = default)
        {
            Paths.Add(settingsPath);
            ExpectedHashes.Add(expectedSha256);
            CouldEditWhileSaving.Add(ViewModel?.CanEditSettings ?? false);
            if (Throws)
            {
                throw new SettingsChangedException(settingsPath);
            }
            if (Saves)
            {
                FileSettingsWriter.Write(settingsPath, json, expectedSha256);
            }
            return Task.FromResult(Saves);
        }
    }
}
