using ParentalControl.Linux;
using ParentalControl.MacOS;
using ParentalControl.Management;
using ParentalControl.Tests.Emulators;
using ParentalControl.Tracking;
using ParentalControl.UI;
using ParentalControl.UI.Localization;

namespace ParentalControl.Tests;

// The interface of Linux and macOS never runs as root (M13, M18, M19): what needs an administrator
// goes through the CLI next to it, started by pkexec or osascript once an administrator has
// authenticated. The accounts come from getent and dscl.
public sealed class UnixDesktopTests
{
    [Fact]
    public async Task ElevatedCli_OnLinux_RunsTheCliNextToTheInterfaceThroughPkexec()
    {
        using var directory = new TemporaryDirectory();
        var cli = CreateCli(directory);
        var command = $"{UnixElevatedCli.Pkexec} {cli} --backup-db";
        var commands = new RecordingCommands().Returning(command, new CommandResult(0, "/backups/tracking-1.db\n", ""));

        var result = await new UnixElevatedCli(cli, commands, macOS: false).RunAsync(["--backup-db"]);

        Assert.Equal(new CommandResult(0, "/backups/tracking-1.db\n", ""), result);
        Assert.Equal([command], commands.Calls);
    }

    // pkexec exits with 126 when the dialog is dismissed, with 127 when nobody authenticates.
    [Theory]
    [InlineData(126, null)]
    [InlineData(127, null)]
    [InlineData(5, 5)]
    [InlineData(1, 1)]
    public async Task ElevatedCli_OnLinux_TellsACancelledAuthenticationFromAFailure(int exitCode, int? expected)
    {
        using var directory = new TemporaryDirectory();
        var cli = CreateCli(directory);
        var commands = new RecordingCommands()
            .Returning($"{UnixElevatedCli.Pkexec} {cli} --install-service", new CommandResult(exitCode, "", "error"));

        var result = await new UnixElevatedCli(cli, commands, macOS: false).RunAsync(["--install-service"]);

        Assert.Equal(expected, result?.ExitCode);
    }

    [Fact]
    public async Task ElevatedCli_WithoutTheCli_AsksForNothing()
    {
        using var directory = new TemporaryDirectory();
        var commands = new RecordingCommands();
        var cli = new UnixElevatedCli(directory.Combine("ParentalControl"), commands, macOS: false);

        await Assert.ThrowsAsync<FileNotFoundException>(() => cli.RunAsync(["--install-service"]));
        Assert.Empty(commands.Calls);
    }

    // Every word reaches the shell quoted, so a path with spaces or quotes stays one argument; the
    // errors join the output and the exit code ends it, because "do shell script" keeps only the
    // output of a command that succeeds.
    [Fact]
    public void ElevatedCli_OnMacOS_QuotesEveryWordForTheShell()
    {
        var script = UnixElevatedCli.BuildAppleScript(
            "/Applications/Parental \"Control\".app/Contents/MacOS/ParentalControl",
            ["--save-settings", "/private/var/folders/a b/settings.json", "--expected-sha256", ""]);

        Assert.Equal(
            """do shell script (quoted form of "/Applications/Parental \"Control\".app/Contents/MacOS/ParentalControl") & " " & (quoted form of "--save-settings") & " " & (quoted form of "/private/var/folders/a b/settings.json") & " " & (quoted form of "--expected-sha256") & " " & (quoted form of "") & " 2>&1; printf '\\n%s' \"$?\"" with administrator privileges without altering line endings""",
            script);
    }

    [Fact]
    public async Task ElevatedCli_OnMacOS_ReadsTheOutputAndTheExitCodeOfTheCli()
    {
        using var directory = new TemporaryDirectory();
        var cli = CreateCli(directory);
        var script = UnixElevatedCli.BuildAppleScript(cli, ["--integrity-check"]);
        var commands = new RecordingCommands()
            .Returning($"{UnixElevatedCli.Osascript} -e {script}", new CommandResult(0, "Database integrity: INVALID\n\n1\n", ""));

        var result = await new UnixElevatedCli(cli, commands, macOS: true).RunAsync(["--integrity-check"]);

        Assert.Equal(new CommandResult(1, "Database integrity: INVALID\n", "Database integrity: INVALID\n"), result);
    }

    [Fact]
    public void ElevatedCli_OnMacOS_TellsACancelledWindowFromOtherErrors()
    {
        Assert.Equal(
            new CommandResult(0, "Settings saved: /x\n", ""),
            UnixElevatedCli.ReadOsascriptResult(new CommandResult(0, "Settings saved: /x\n\n0\n", "")));
        Assert.Null(UnixElevatedCli.ReadOsascriptResult(
            new CommandResult(1, "", "0:263: execution error: User canceled. (-128)\n")));

        // An error of osascript itself, or an output without the exit code, stays as it is.
        var syntax = new CommandResult(1, "", "0:12: syntax error: Expected end of line. (-2741)\n");
        Assert.Same(syntax, UnixElevatedCli.ReadOsascriptResult(syntax));
        var unexpected = new CommandResult(0, "no exit code", "");
        Assert.Same(unexpected, UnixElevatedCli.ReadOsascriptResult(unexpected));
    }

    // On a Mac the script compiles as it is, and runs without the administrator privileges that
    // would open the authentication window: words with spaces, quotes and dollars reach the CLI
    // unchanged, and its errors and exit code come back.
    [OSFact("macos")]
    [System.Runtime.Versioning.SupportedOSPlatform("macos")]
    public async Task ElevatedCli_OnMacOS_RunsInTheShellOfTheMac()
    {
        using var directory = new TemporaryDirectory();
        var folder = directory.Combine("Parental \"Control\" $HOME");
        Directory.CreateDirectory(folder);
        var cli = Path.Combine(folder, "ParentalControl");
        File.WriteAllText(cli, "#!/bin/sh\nfor word in \"$@\"; do printf '[%s]\\n' \"$word\"; done\necho failed >&2\nexit 3\n");
        File.SetUnixFileMode(cli, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var script = UnixElevatedCli.BuildAppleScript(cli, ["--save-settings", "a b/'c' \"d\" \\e $f", ""]);

        var compiled = await SystemCommandRunner.Instance.RunAsync(
            "/usr/bin/osacompile", ["-o", directory.Combine("elevated.scpt"), "-e", script]);
        var result = UnixElevatedCli.ReadOsascriptResult(await SystemCommandRunner.Instance.RunAsync(
            UnixElevatedCli.Osascript,
            ["-e", script.Replace(" with administrator privileges", "", StringComparison.Ordinal)]));

        Assert.Equal(0, compiled.ExitCode);
        const string printed = "[--save-settings]\n[a b/'c' \"d\" \\e $f]\n[]\nfailed\n";
        Assert.Equal(new CommandResult(3, printed, printed), result);
    }

    [OSFact("macos")]
    public async Task ElevatedCli_OnMacOS_KnowsTheCancellationOfOsascript()
    {
        var cancelled = await SystemCommandRunner.Instance.RunAsync(UnixElevatedCli.Osascript, ["-e", "error number -128"]);

        Assert.Null(UnixElevatedCli.ReadOsascriptResult(cancelled));
    }

    // Reading the installation needs no right; installing and removing go through the elevated
    // CLI, which may fail or find nobody to authenticate.
    [Fact]
    public async Task ProtectionInstaller_ReadsTheServiceAndChangesItThroughTheElevatedCli()
    {
        var query = $"{UnixProtectionInstaller.Systemctl} is-enabled --quiet {UnixProtectionInstaller.SystemdUnit}";
        var cli = new ScriptedElevatedCli(_ => new CommandResult(0, "", ""));
        var enabled = new RecordingCommands();
        var disabled = new RecordingCommands().Returning(query, new CommandResult(1, "", ""));

        Assert.Equal(
            ProtectionInstallation.Service,
            await new UnixProtectionInstaller(cli, enabled, macOS: false).GetInstallationAsync());
        Assert.Equal([query], enabled.Calls);
        Assert.Equal(
            ProtectionInstallation.None,
            await new UnixProtectionInstaller(cli, disabled, macOS: false).GetInstallationAsync());
        Assert.Equal(
            ProtectionInstallation.Service,
            await new UnixProtectionInstaller(cli, enabled, macOS: true, path => path == UnixProtectionInstaller.LaunchdPlist)
                .GetInstallationAsync());
        Assert.Equal(
            ProtectionInstallation.None,
            await new UnixProtectionInstaller(cli, enabled, macOS: true, _ => false).GetInstallationAsync());

        var installer = new UnixProtectionInstaller(cli, enabled, macOS: false);
        await installer.InstallAsync();
        await installer.RemoveAsync();
        Assert.Equal([["--install-service"], ["--uninstall-service"]], cli.Calls);

        await Assert.ThrowsAsync<AuthenticationCancelledException>(
            () => new UnixProtectionInstaller(new ScriptedElevatedCli(_ => null), enabled, macOS: false).InstallAsync());
        // A failure carries what the CLI wrote, for the details of the message.
        var failure = await Assert.ThrowsAsync<CliCommandException>(() => new UnixProtectionInstaller(
            new ScriptedElevatedCli(_ => new CommandResult(1, "Removing the service…\n", "failed\n")), enabled, macOS: true).RemoveAsync());
        Assert.Equal(("--uninstall-service", 1, "Removing the service…\nfailed"), (failure.Command, failure.ExitCode, failure.Output));
    }

    // The interface cannot use the registrars of the CLI: it repeats their names.
    [Fact]
    public void ProtectionInstaller_NamesTheServiceAsTheCliDoes()
    {
        Assert.Equal(SystemdServiceRegistrar.UnitName, UnixProtectionInstaller.SystemdUnit);
        Assert.Equal(SystemdServiceRegistrar.Systemctl, UnixProtectionInstaller.Systemctl);
        Assert.Equal(
            $"{LaunchdServiceRegistrar.DaemonDirectory}/{LaunchdServiceRegistrar.Label}.plist",
            UnixProtectionInstaller.LaunchdPlist);
    }

    [Fact]
    public async Task ElevatedMaintenance_RunsTheCommandsOfTheCli()
    {
        var answers = new Dictionary<string, CommandResult?>
        {
            ["--integrity-check"] = new(0, "Database integrity: OK\n", ""),
            ["--backup-db"] = new(0, "/var/lib/parentalcontrol/backups/tracking-20261223.db\n", ""),
            ["--reset-db"] = new(0, "Database reset: OK\n", "")
        };
        var cli = new ScriptedElevatedCli(arguments => answers[arguments[0]]);
        var maintenance = new ElevatedMaintenanceService(cli);

        Assert.True(await maintenance.IntegrityCheckAsync());
        Assert.Equal("/var/lib/parentalcontrol/backups/tracking-20261223.db", await maintenance.BackupAsync());
        await maintenance.ResetAsync();
        foreach (var outcome in Enum.GetValues<SQLiteRecoveryResult>())
        {
            answers["--repair-db"] = new CommandResult(0, TrackingMaintenanceService.DescribeRepair(outcome) + "\n", "");
            Assert.Equal(outcome, await maintenance.RepairAsync());
        }
        Assert.Equal(["--reset-db", "--yes"], cli.Calls[2]);

        // A damaged database is an answer; any other failure carries what the CLI wrote, once when
        // osascript has joined its output and its errors.
        answers["--integrity-check"] = new CommandResult(1, "Database integrity: INVALID\n", "");
        Assert.False(await maintenance.IntegrityCheckAsync());
        answers["--integrity-check"] = new CommandResult(1, "", "Database operation failed: disk I/O error.\n");
        var failure = await Assert.ThrowsAsync<CliCommandException>(() => maintenance.IntegrityCheckAsync());
        Assert.Equal(("--integrity-check", "Database operation failed: disk I/O error."), (failure.Command, failure.Message));
        answers["--backup-db"] = new CommandResult(1, "Disk full.\n", "Disk full.\n");
        Assert.Equal("Disk full.", (await Assert.ThrowsAsync<CliCommandException>(() => maintenance.BackupAsync())).Output);
        answers["--backup-db"] = new CommandResult(1, "", "");
        Assert.Equal("--backup-db exited with code 1.", (await Assert.ThrowsAsync<CliCommandException>(() => maintenance.BackupAsync())).Message);

        answers["--reset-db"] = null;
        await Assert.ThrowsAsync<AuthenticationCancelledException>(() => maintenance.ResetAsync());
    }

    // Closing the dialog of polkit is not a failure of the CLI, whatever it was asked to do.
    [Fact]
    public async Task ViewModel_SaysThatNothingChangedWhenTheAuthenticationIsCancelled()
    {
        using var harness = new ViewModelHarness
        {
            Maintenance = new ElevatedMaintenanceService(new ScriptedElevatedCli(_ => null))
        };
        harness.Scheduler.OnInstall = () => throw new AuthenticationCancelledException();
        var viewModel = harness.Create();

        await viewModel.IntegrityCommand.ExecuteAsync();

        Assert.Equal(StatusKind.Warning, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("AuthenticationCancelled"), viewModel.StatusText);

        await viewModel.ActivateProtectionCommand.ExecuteAsync();

        Assert.Equal(1, harness.Scheduler.InstallCalls);
        Assert.Equal(StatusKind.Warning, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("AuthenticationCancelled"), viewModel.StatusText);
        Assert.True(viewModel.ActivateProtectionCommand.CanExecute(null));
    }

    // A failed maintenance says what failed in the language of the interface, and keeps what the
    // CLI wrote for the details.
    [Fact]
    public async Task ViewModel_ExplainsAFailedMaintenanceAndKeepsWhatTheCliWrote()
    {
        using var harness = new ViewModelHarness
        {
            Maintenance = new ElevatedMaintenanceService(new ScriptedElevatedCli(
                _ => new CommandResult(1, "", "Database operation failed: database or disk is full.\n")))
        };
        var viewModel = harness.Create();

        await viewModel.BackupCommand.ExecuteAsync();

        Assert.Equal(StatusKind.Error, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("BackupFailed"), viewModel.StatusText);
        Assert.EndsWith("Database operation failed: database or disk is full.", viewModel.StatusDetails);
        Assert.Contains("--backup-db", viewModel.StatusDetails);

        await viewModel.ResetCommand.ExecuteAsync();
        Assert.Equal(UiStrings.Get("BackupFailed"), viewModel.StatusText);
        harness.Dialogs.ConfirmAnswer = true;
        await viewModel.ResetCommand.ExecuteAsync();
        Assert.Equal(UiStrings.Get("ResetFailed"), viewModel.StatusText);
    }

    // Settings that the user owns, such as those of an extracted archive, are saved directly: the
    // CLI would leave files of root among them.
    [Fact]
    public async Task SettingsWriter_AsksForAnAdministratorOnlyForSettingsOfRoot()
    {
        using var directory = new TemporaryDirectory();
        var settings = directory.Combine("appsettings.json");
        File.WriteAllText(settings, "{}");
        var elevated = new RecordingSettingsWriter();

        Assert.True(await new UnixSettingsWriter(elevated, _ => true)
            .WriteAsync(settings, """{ "ParentalControl": {} }""", FileSettingsWriter.ComputeSha256(settings)));
        Assert.Empty(elevated.Paths);
        Assert.Equal("""{ "ParentalControl": {} }""", File.ReadAllText(settings));

        var writer = new UnixSettingsWriter(elevated, _ => false);
        Assert.True(writer.RequiresElevation);
        Assert.True(await writer.WriteAsync(settings, "{}", null));
        Assert.Equal([settings], elevated.Paths);
    }

    [Fact]
    public void Accounts_OnLinux_ListPeopleAndTheAccountRunningTheInterface()
    {
        var getent = new EmulatedGetent(
        [
            "root:x:0:0:root:/root:/bin/bash",
            "mamma:x:1000:1000:Anna Rossi,,,:/home/mamma:/bin/bash",
            "marco:x:1001:1001::/home/marco:/bin/bash",
            "nobody:x:65534:65534:nobody:/nonexistent:/usr/sbin/nologin",
            "tecnico:x:900:900:Tecnico:/home/tecnico:/bin/bash"
        ]);
        var tools = new EmulatedTools(getent);

        var accounts = new UnixUserAccounts(tools, macOS: false, "tecnico");

        Assert.Equal(new UserAccount("S-1-22-1-900", "Tecnico"), accounts.Current);
        Assert.Equal(
        [
            new UserAccount("S-1-22-1-1000", "Anna Rossi"),
            new UserAccount("S-1-22-1-1001", "marco"),
            new UserAccount("S-1-22-1-900", "Tecnico")
        ], accounts.List());
        Assert.Null(new UnixUserAccounts(tools, macOS: false, "missing").Current);
    }

    [Fact]
    public void Accounts_OnMacOS_ReadTheFullNamesOfPeople()
    {
        var dscl = new EmulatedDscl(
            ["_www 70", "root 0", "daemon 1", "mamma 501", "marco 502"],
            new Dictionary<string, string> { ["mamma"] = "Anna", ["marco"] = "Marco", ["root"] = "System" });
        var tools = new EmulatedTools(dscl);

        var accounts = new UnixUserAccounts(tools, macOS: true, "root");

        Assert.Equal(new UserAccount("S-1-22-1-0", "System"), accounts.Current);
        Assert.Equal(
        [
            new UserAccount("S-1-22-1-501", "Anna"),
            new UserAccount("S-1-22-1-502", "Marco"),
            new UserAccount("S-1-22-1-0", "System")
        ], accounts.List());
    }

    [Fact]
    public void Accounts_WithoutTheirTool_StillKnowNoAccount()
    {
        var accounts = new UnixUserAccounts(new RecordingCommands()
            .Returning($"{UnixUserAccounts.Getent} passwd", new CommandResult(2, "", ""))
            .Returning($"{UnixUserAccounts.Getent} passwd mamma", new CommandResult(2, "", "")), macOS: false, "mamma");

        Assert.Null(accounts.Current);
        Assert.Empty(accounts.List());
    }

    // "<key>@linux" and "<key>@macos" replace the text of Windows on their system, "<key>@unix" on
    // both; the specific variant wins, and no variant stays among the texts.
    [Theory]
    [InlineData(null, "Windows", "Windows only")]
    [InlineData("linux", "Linux", "Unix")]
    [InlineData("macos", "Unix", "Unix")]
    public void Texts_TakeTheVariantsOfTheirSystem(string? system, string theme, string hint)
    {
        var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Theme"] = "Windows",
            ["Theme@linux"] = "Linux",
            ["Theme@unix"] = "Unix",
            ["Hint"] = "Windows only",
            ["Hint@unix"] = "Unix"
        };

        UiStrings.ApplySystemVariants(texts, system);

        Assert.Equal(theme, texts["Theme"]);
        Assert.Equal(hint, texts["Hint"]);
        Assert.Equal(["Hint", "Theme"], texts.Keys.Order(StringComparer.Ordinal));
    }

    private static string CreateCli(TemporaryDirectory directory)
    {
        var cli = directory.Combine("ParentalControl");
        File.WriteAllText(cli, "");
        return cli;
    }

    // Answers like the CLI would, as the test decides; null when nobody authenticates.
    private sealed class ScriptedElevatedCli(Func<IReadOnlyList<string>, CommandResult?> answer) : IElevatedCli
    {
        public List<IReadOnlyList<string>> Calls { get; } = [];

        public Task<CommandResult?> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            Calls.Add(arguments.ToArray());
            return Task.FromResult(answer(arguments));
        }
    }

    private sealed class RecordingSettingsWriter : ISettingsWriter
    {
        public List<string> Paths { get; } = [];

        public bool RequiresElevation => true;

        public Task<bool> WriteAsync(
            string settingsPath,
            string json,
            string? expectedSha256,
            CancellationToken cancellationToken = default)
        {
            Paths.Add(settingsPath);
            return Task.FromResult(true);
        }
    }
}
