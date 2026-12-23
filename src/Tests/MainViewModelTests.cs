using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Tracking;
using ParentalControl.UI;
using ParentalControl.UI.Localization;

namespace ParentalControl.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public async Task Editing_TracksAndDescribesTheUnsavedChanges()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();
        Assert.False(viewModel.HasUnsavedChanges);
        Assert.False(viewModel.SaveSettingsCommand.CanExecute(null));
        Assert.False(viewModel.DiscardChangesCommand.CanExecute(null));

        viewModel.RefreshIntervalText = "30";
        Assert.True(viewModel.HasUnsavedChanges);
        Assert.True(viewModel.SaveSettingsCommand.CanExecute(null));
        Assert.Equal("1 modifica non salvata: intervallo di aggiornamento", viewModel.UnsavedChangesText);

        // Going back to the saved value is not a change.
        viewModel.RefreshIntervalText = " 60 ";
        Assert.False(viewModel.HasUnsavedChanges);
        Assert.Equal("", viewModel.UnsavedChangesText);

        viewModel.UpstreamDns = "9.9.9.9";
        viewModel.Categories.Single(category => category.Name == "gambling").Enabled = true;
        Assert.Equal("2 modifiche non salvate: server DNS, Gioco d'azzardo", viewModel.UnsavedChangesText);

        viewModel.BackupCountText = "5";
        viewModel.BlockedDomain = "example.com";
        await viewModel.AddBlockedDomainCommand.ExecuteAsync();
        Assert.Equal(
            "4 modifiche non salvate: server DNS, backup da conservare, Gioco d'azzardo, example.com",
            viewModel.UnsavedChangesText);

        await viewModel.AddCategoryCommand.ExecuteAsync();
        Assert.Equal(
            "5 modifiche non salvate: server DNS, backup da conservare, Gioco d'azzardo e altre 2",
            viewModel.UnsavedChangesText);
        Assert.Equal(5, viewModel.PendingChanges.Count);
    }

    [Fact]
    public async Task Save_WritesTheSettingsAndKeepsUnknownValuesAndABackup()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();
        viewModel.RefreshIntervalText = "45";
        viewModel.UpstreamDns = "9.9.9.9:5353";
        viewModel.BackupCountText = "4";
        viewModel.Categories.Single(category => category.Name == "adult").Enabled = true;
        viewModel.BlockedDomain = "https://www.Example.com/page?id=1";
        await viewModel.AddBlockedDomainCommand.ExecuteAsync();

        await viewModel.SaveSettingsCommand.ExecuteAsync();
        await viewModel.PendingApplyConfirmation;

        var saved = harness.ReadSettings();
        var parental = saved["ParentalControl"]!;
        Assert.Equal(45, parental["RefreshIntervalMinutes"]!.GetValue<int>());
        Assert.Equal("www.example.com", Assert.Single(parental["BlockedDomains"]!.AsArray())!.GetValue<string>());
        Assert.True(parental["CategoryLists"]!["adult"]!["Enabled"]!.GetValue<bool>());
        Assert.Equal("kept", parental["CategoryLists"]!["adult"]!["Notes"]!.GetValue<string>());
        Assert.Equal("9.9.9.9:5353", parental["Tracking"]!["UpstreamDns"]!.GetValue<string>());
        Assert.Equal(4, parental["Tracking"]!["BackupCount"]!.GetValue<int>());
        // The DNS port is not editable: the value in the file is kept, like any unknown setting.
        Assert.Equal(5300, parental["Tracking"]!["DnsPort"]!.GetValue<int>());
        Assert.Null(parental["Tracking"]!["SchemaVersion"]);
        Assert.Equal("kept", saved["Custom"]!.GetValue<string>());
        Assert.Single(Directory.GetFiles(harness.Directory.Path, "appsettings.json.backup-*"));
        Assert.False(File.Exists(harness.SettingsPath + ".tmp"));
        Assert.False(viewModel.HasUnsavedChanges);
        Assert.Equal(StatusKind.Success, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("SettingsSavedNotInstalled"), viewModel.StatusText);
    }

    [Fact]
    public async Task Save_RejectsInvalidValuesAndShowsWhereToFixThem()
    {
        using var harness = new ViewModelHarness();
        var original = File.ReadAllText(harness.SettingsPath);
        var viewModel = harness.Create();
        var focus = new List<string>();
        viewModel.FocusRequested += (_, element) => focus.Add(element);

        viewModel.RefreshIntervalText = "4";
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        Assert.Equal((int)AppPage.Settings, viewModel.SelectedPageIndex);
        Assert.False(viewModel.IsAdvancedExpanded);
        Assert.Equal("RefreshIntervalTextBox", focus[^1]);

        viewModel.RefreshIntervalText = "60";
        viewModel.UpstreamDns = "127.0.0.1:5300";
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        Assert.Equal(StatusKind.Error, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("ValidationDnsLoop"), viewModel.StatusText);
        Assert.True(viewModel.IsAdvancedExpanded);
        Assert.Equal("UpstreamDnsBox", focus[^1]);

        viewModel.UpstreamDns = "1.1.1.1";
        await viewModel.AddCategoryCommand.ExecuteAsync();
        var custom = viewModel.SelectedCategory!;
        custom.Name = "Configured";
        viewModel.SelectedPageIndex = (int)AppPage.Overview;
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        Assert.Equal((int)AppPage.Protection, viewModel.SelectedPageIndex);
        Assert.Same(custom, viewModel.SelectedCategory);
        Assert.Equal("CategoryNameBox", focus[^1]);
        Assert.Equal($"Configured: {UiStrings.Get("ValidationCategoryNameReserved")}", viewModel.StatusText);
        Assert.Equal(viewModel.StatusText, viewModel.Error);

        custom.Name = "School";
        custom.Enabled = true;
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        Assert.Equal("CategorySourcesBox", focus[^1]);
        Assert.Equal($"School: {UiStrings.Get("ValidationCategoryNoSources")}", viewModel.StatusText);
        Assert.Equal(original, File.ReadAllText(harness.SettingsPath));
    }

    [Fact]
    public void Indexer_ValidatesEveryEditableValue()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();
        Assert.Equal("", viewModel.Error);

        viewModel.RefreshIntervalText = "abc";
        viewModel.UpstreamDns = "example.com";
        viewModel.DatabasePath = "relative.db";
        viewModel.BackupDirectory = "";
        viewModel.BackupCountText = "366";
        viewModel.BlockedDomain = "invalid/domain";

        Assert.NotEmpty(viewModel[nameof(MainViewModel.RefreshIntervalText)]);
        Assert.Equal(UiStrings.Get("ValidationDnsAddress"), viewModel[nameof(MainViewModel.UpstreamDns)]);
        Assert.Equal(UiStrings.Get("ValidationDatabasePath"), viewModel[nameof(MainViewModel.DatabasePath)]);
        Assert.Equal(UiStrings.Get("ValidationBackupDirectory"), viewModel[nameof(MainViewModel.BackupDirectory)]);
        Assert.NotEmpty(viewModel[nameof(MainViewModel.BackupCountText)]);
        Assert.Equal(UiStrings.Get("ValidationDomain"), viewModel[nameof(MainViewModel.BlockedDomain)]);
        Assert.Empty(viewModel["UnknownColumn"]);

        viewModel.BlockedDomain = "";
        Assert.Empty(viewModel[nameof(MainViewModel.BlockedDomain)]);
        viewModel.BlockedDomain = "https://example.com/page";
        Assert.Empty(viewModel[nameof(MainViewModel.BlockedDomain)]);
    }

    [Fact]
    public async Task ReadOnlySettings_CannotBeChangedAndOfferAnAdministratorRestart()
    {
        using var harness = new ViewModelHarness { CanModify = false };
        var original = File.ReadAllText(harness.SettingsPath);
        var viewModel = harness.Create();

        Assert.True(viewModel.IsReadOnly);
        Assert.False(viewModel.CanEditSettings);
        Assert.Equal(UiStrings.Get("ReadOnlyMessage"), viewModel.ReadOnlyMessage);
        Assert.True(viewModel.CanRestartAsAdministrator);
        Assert.False(viewModel.UseRecommendedCommand.CanExecute(null));
        Assert.False(viewModel.AddCategoryCommand.CanExecute(null));
        Assert.False(viewModel.AddBlockedDomainCommand.CanExecute(null));
        Assert.False(viewModel.RestoreDefaultsCommand.CanExecute(null));

        viewModel.RefreshIntervalText = "30";
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        Assert.Equal(StatusKind.Warning, viewModel.StatusKind);
        Assert.Equal(viewModel.ReadOnlyMessage, viewModel.StatusText);
        Assert.Equal(original, File.ReadAllText(harness.SettingsPath));

        // Pending changes are confirmed first: cancelling keeps the window as it is.
        await viewModel.RestartAsAdministratorCommand.ExecuteAsync();
        Assert.Null(harness.Session.RestartLanguage);

        harness.Dialogs.SaveChoice = SaveChangesChoice.Discard;
        await viewModel.RestartAsAdministratorCommand.ExecuteAsync();
        Assert.Equal("it-IT", harness.Session.RestartLanguage);
        Assert.Equal(nameof(ThemeChoice.System), harness.Session.RestartTheme);
        Assert.False(harness.Session.ShutdownCalled);
        Assert.Equal(StatusKind.Warning, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("ElevationCancelled"), viewModel.StatusText);

        harness.Session.RestartResult = true;
        await viewModel.RestartAsAdministratorCommand.ExecuteAsync();
        Assert.True(harness.Session.ShutdownCalled);

        harness.Session.IsElevated = true;
        Assert.False(harness.Create().CanRestartAsAdministrator);
    }

    [Theory]
    [InlineData("{ \"ParentalControl\": { \"RefreshIntervalMinutes\": ")]
    [InlineData("{ \"ParentalControl\": { \"RefreshIntervalMinutes\": \"often\" } }")]
    public void UnreadableSettingsFile_OpensReadOnlyAndExplainsTheProblem(string content)
    {
        using var harness = new ViewModelHarness();
        File.WriteAllText(harness.SettingsPath, content);

        var viewModel = harness.Create();

        Assert.True(viewModel.IsReadOnly);
        // Administrator rights would not help: the file itself must be fixed.
        Assert.False(viewModel.CanRestartAsAdministrator);
        Assert.Equal(UiStrings.Get("ReadOnlyInvalidFile"), viewModel.ReadOnlyMessage);
        Assert.Equal(viewModel.ReadOnlyMessage, viewModel.StatusText);
        Assert.Equal(StatusKind.Error, viewModel.StatusKind);
        // What is wrong in the file is in the details of the message, as the parser wrote it.
        Assert.True(viewModel.HasStatusDetails);
        Assert.Equal("60", viewModel.RefreshIntervalText);
        Assert.Equal(content, File.ReadAllText(harness.SettingsPath));
    }

    [UnprivilegedFact]
    public async Task Save_ExplainsThatTheFileRequiresAdministratorRights()
    {
        using var harness = new ViewModelHarness();
        var original = File.ReadAllText(harness.SettingsPath);
        var viewModel = harness.Create();
        viewModel.RefreshIntervalText = "30";
        using var readOnly = new ReadOnlyFile(harness.SettingsPath);

        await viewModel.SaveSettingsCommand.ExecuteAsync();

        Assert.Equal(StatusKind.Error, viewModel.StatusKind);
        Assert.Equal(
            string.Format(CultureInfo.CurrentCulture, UiStrings.Get("SettingsRequireAdministrator"), harness.SettingsPath),
            viewModel.StatusText);
        Assert.Equal(original, File.ReadAllText(harness.SettingsPath));
        Assert.False(File.Exists(harness.SettingsPath + ".tmp"));
        Assert.True(viewModel.HasUnsavedChanges);
    }

    [Fact]
    public async Task Save_KeepsTheTenNewestSettingsBackups()
    {
        using var harness = new ViewModelHarness();
        for (var day = 1; day <= 12; day++)
        {
            File.WriteAllText($"{harness.SettingsPath}.backup-200001{day:00}-000000-000", "{}");
        }
        var viewModel = harness.Create();
        viewModel.RefreshIntervalText = "30";

        await viewModel.SaveSettingsCommand.ExecuteAsync();

        var backups = Directory.GetFiles(harness.Directory.Path, "appsettings.json.backup-*")
            .Select(Path.GetFileName)
            .ToArray();
        Assert.Equal(10, backups.Length);
        Assert.DoesNotContain("appsettings.json.backup-20000101-000000-000", backups);
        Assert.DoesNotContain("appsettings.json.backup-20000103-000000-000", backups);
        Assert.Contains("appsettings.json.backup-20000104-000000-000", backups);
    }

    [Fact]
    public async Task Discard_RestoresTheSavedSettings()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();
        viewModel.RefreshIntervalText = "30";
        viewModel.Categories.Single(category => category.Name == "social").Enabled = true;
        await viewModel.AddCategoryCommand.ExecuteAsync();

        await viewModel.DiscardChangesCommand.ExecuteAsync();

        Assert.False(viewModel.HasUnsavedChanges);
        Assert.Equal("60", viewModel.RefreshIntervalText);
        Assert.Equal(6, viewModel.Categories.Count);
        Assert.All(viewModel.Categories, category => Assert.False(category.Enabled));
        Assert.Equal(UiStrings.Get("ChangesDiscarded"), viewModel.StatusText);
    }

    [Fact]
    public async Task Users_CanBeExemptedAndSavedWithTheBlocksForEveryone()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();
        Assert.Equal(["Genitore", "Marco"], viewModel.Users.Select(user => user.Name));
        Assert.All(viewModel.Users, user => Assert.True(user.IsFiltered));
        var parent = viewModel.Users[0];
        Assert.True(parent.HasDetail);
        Assert.Equal("Il tuo account", parent.DetailText);
        Assert.False(viewModel.Users[1].HasDetail);
        Assert.Equal("", viewModel.Users[1].DetailText);
        Assert.False(viewModel.HasExemptNotice);
        Assert.Equal(nameof(UserFilterMode.ActiveSession), viewModel.SelectedUserFilterMode!.Key);

        parent.IsFiltered = false;
        viewModel.Categories.Single(category => category.Name == "malware").ForEveryone = true;
        viewModel.SitesForEveryone = true;
        viewModel.SelectedUserFilterMode = viewModel.UserFilterModeOptions
            .Single(option => option.Key == nameof(UserFilterMode.AnySession));
        Assert.Equal("Esente", parent.StateText);
        Assert.Equal(
            "4 modifiche non salvate: regola con più utenti, siti aggiunti a mano per tutti, Siti pericolosi, Genitore",
            viewModel.UnsavedChangesText);

        await viewModel.SaveSettingsCommand.ExecuteAsync();
        await viewModel.PendingApplyConfirmation;

        var users = harness.ReadSettings()["ParentalControl"]!["Users"]!;
        Assert.Equal("AnySession", users["Mode"]!.GetValue<string>());
        var exempt = Assert.Single(users["Exempt"]!.AsArray())!;
        Assert.Equal(FakeAccounts.ParentSid, exempt["Sid"]!.GetValue<string>());
        Assert.Equal("Genitore", exempt["Name"]!.GetValue<string>());
        Assert.Equal(
            ["configured", "malware"],
            users["Everyone"]!.AsArray().Select(category => category!.GetValue<string>()));
        Assert.False(viewModel.HasUnsavedChanges);
        Assert.Equal(UiStrings.Get("ExemptNoticeSelf"), viewModel.ExemptNoticeText);

        var reopened = harness.Create();
        Assert.False(reopened.Users.Single(user => user.Sid == FakeAccounts.ParentSid).IsFiltered);
        Assert.True(reopened.Users.Single(user => user.Sid == FakeAccounts.ChildSid).IsFiltered);
        Assert.True(reopened.Categories.Single(category => category.Name == "malware").ForEveryone);
        Assert.True(reopened.SitesForEveryone);
        Assert.Equal(nameof(UserFilterMode.AnySession), reopened.SelectedUserFilterMode!.Key);
        Assert.False(reopened.HasUnsavedChanges);
    }

    [Fact]
    public async Task Users_RemovedAccountsStayExemptUntilFilteredAgain()
    {
        using var harness = new ViewModelHarness();
        harness.WriteSettings(root => root["ParentalControl"]!["Users"] = new JsonObject
        {
            ["Mode"] = "AnySession",
            ["Exempt"] = new JsonArray(new JsonObject
            {
                ["Sid"] = "S-1-5-21-100-200-300-1009",
                ["Name"] = "Nonna"
            }),
            ["Everyone"] = new JsonArray()
        });
        var viewModel = harness.Create();

        var removed = viewModel.Users[^1];
        Assert.Equal("Nonna", removed.Name);
        Assert.True(removed.IsMissing);
        Assert.True(removed.HasDetail);
        Assert.False(removed.IsFiltered);
        Assert.Equal("Non più presente su questo computer", removed.DetailText);
        Assert.Equal("Esenti dal filtro: Nonna", viewModel.ExemptNoticeText);

        viewModel.Users[0].IsFiltered = false;
        viewModel.SelectedUserFilterMode = viewModel.UserFilterModeOptions[0];
        await viewModel.DiscardChangesCommand.ExecuteAsync();
        Assert.True(viewModel.Users[0].IsFiltered);
        Assert.Equal(nameof(UserFilterMode.AnySession), viewModel.SelectedUserFilterMode.Key);

        viewModel.Users.Single(user => user.IsMissing).IsFiltered = true;
        Assert.Equal("1 modifica non salvata: Nonna", viewModel.UnsavedChangesText);
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        await viewModel.PendingApplyConfirmation;

        Assert.Empty(harness.ReadSettings()["ParentalControl"]!["Users"]!["Exempt"]!.AsArray());
        Assert.DoesNotContain(viewModel.Users, user => user.IsMissing);
        Assert.False(viewModel.HasExemptNotice);
    }

    [Fact]
    public void Users_WithoutTheListOfAccountsOnlyTheCurrentOneIsShown()
    {
        using var harness = new ViewModelHarness();
        harness.Accounts.Failure = new Win32Exception(5);

        Assert.Equal(FakeAccounts.ParentSid, Assert.Single(harness.Create().Users).Sid);

        harness.Accounts.Current = null;
        Assert.Empty(harness.Create().Users);
    }

    [Fact]
    public async Task Users_LockTheBrowsersAndShowWhereTheProtectionDidIt()
    {
        using var harness = new ViewModelHarness();
        harness.Scheduler.Installation = ProtectionInstallation.Service;
        var statusFile = new ServiceStatusFile(InstallationPaths.ResolveStatusPath(harness.SettingsPath));
        statusFile.Write(new ServiceStatus { BrowserPolicies = new BrowserPolicyStatus() });
        var viewModel = harness.Create();
        Assert.True(viewModel.LockBrowsers);
        // Nothing is said about the browsers before the protection is found installed.
        Assert.False(viewModel.HasBrowserLockStatus);

        await viewModel.InitializeAsync();
        Assert.Equal(UiStrings.Get("BrowserLockPending"), viewModel.BrowserLockStatusText);
        Assert.False(viewModel.IsBrowserLockApplied);
        Assert.True(viewModel.HasBrowserLockDetails);
        Assert.False(viewModel.HasBrowsersFound);
        Assert.False(viewModel.HasUnmanagedBrowsers);

        // An account no longer on the computer is shown by its SID.
        statusFile.Write(new ServiceStatus
        {
            BrowserPolicies = new BrowserPolicyStatus
            {
                Users = [FakeAccounts.ChildSid, "S-1-5-21-100-200-300-1009"],
                Browsers = ["Chrome", "Opera"],
                Unmanaged = ["Opera"]
            }
        });
        await viewModel.RefreshStatusCommand.ExecuteAsync();
        Assert.Equal("Bloccato per: Marco, S-1-5-21-100-200-300-1009.", viewModel.BrowserLockStatusText);
        Assert.True(viewModel.IsBrowserLockApplied);
        Assert.Equal("Browser trovati: Chrome, Opera.", viewModel.BrowsersFoundText);
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, UiStrings.Get("BrowserLockUnmanaged"), "Opera"), viewModel.UnmanagedBrowsersText);
        Assert.False(viewModel.HasBrowserLockFailures);

        // Nothing is said to be on its way while the lock fails for a filtered account.
        statusFile.Write(new ServiceStatus
        {
            BrowserPolicies = new BrowserPolicyStatus { Failed = [FakeAccounts.ChildSid] }
        });
        await viewModel.RefreshStatusCommand.ExecuteAsync();
        Assert.False(viewModel.HasBrowserLockStatus);
        Assert.StartsWith("Non applicato per: Marco.", viewModel.BrowserLockFailedText);
        Assert.True(viewModel.HasBrowserLockDetails);

        viewModel.LockBrowsers = false;
        Assert.Equal("1 modifica non salvata: DNS sicuro dei browser", viewModel.UnsavedChangesText);
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        await viewModel.PendingApplyConfirmation;

        Assert.False(harness.ReadSettings()["ParentalControl"]!["Users"]!["LockBrowsers"]!.GetValue<bool>());
        Assert.False(viewModel.HasBrowserLockStatus);
        // With the lock turned off a failure is no longer a concern.
        Assert.False(viewModel.HasBrowserLockFailures);
        Assert.False(harness.Create().LockBrowsers);

        harness.Scheduler.Installation = ProtectionInstallation.None;
        await viewModel.RefreshStatusCommand.ExecuteAsync();
        Assert.False(viewModel.HasBrowserLockDetails);
    }

    [Fact]
    public async Task Categories_AddedByAnUpdateAreOfferedTurnedOff()
    {
        using var harness = new ViewModelHarness
        {
            DefaultSettings = """
                {
                  "ParentalControl": {
                    "CategoryLists": {
                      "bypass": { "Enabled": true, "Urls": [ "https://lists.example/bypass.txt" ] },
                      "adult": { "Enabled": true, "Urls": [ "https://lists.example/other.txt" ] },
                      "School": { "Enabled": true, "Urls": [ "https://lists.example/school.txt" ] }
                    }
                  }
                }
                """
        };
        var viewModel = harness.Create();

        Assert.Equal(
            new[] { "adult", "gambling", "malware", "fakenews", "bypass", "social", "tracking" },
            viewModel.Categories.Select(category => category.Name));
        var bypass = viewModel.Categories.Single(category => category.Name == "bypass");
        Assert.False(bypass.Enabled);
        Assert.Equal("https://lists.example/bypass.txt", bypass.UrlsText);
        Assert.Equal("Elusione del filtro", bypass.DisplayName);
        Assert.Equal("https://lists.example/adult.txt", viewModel.Categories[0].UrlsText);
        Assert.False(viewModel.HasUnsavedChanges);

        await viewModel.UseRecommendedCommand.ExecuteAsync();
        Assert.True(bypass.Enabled);
        Assert.Equal("5 di 7 attive", viewModel.CategoryCountText);
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        await viewModel.PendingApplyConfirmation;
        Assert.True(harness.ReadSettings()["ParentalControl"]!["CategoryLists"]!["bypass"]!["Enabled"]!.GetValue<bool>());

        // Damaged defaults offer nothing more than the settings file.
        harness.DefaultSettings = "{ damaged";
        harness.WriteSettings();
        Assert.Equal(6, harness.Create().Categories.Count);
    }

    [Fact]
    public async Task ConfirmPendingChanges_FollowsTheUserChoice()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();
        Assert.True(await viewModel.ConfirmPendingChangesAsync());
        Assert.Equal(0, harness.Dialogs.SaveQuestions);

        viewModel.RefreshIntervalText = "30";
        Assert.False(await viewModel.ConfirmPendingChangesAsync());
        Assert.True(viewModel.HasUnsavedChanges);

        harness.Dialogs.SaveChoice = SaveChangesChoice.Discard;
        Assert.True(await viewModel.ConfirmPendingChangesAsync());
        Assert.Equal("60", viewModel.RefreshIntervalText);

        // Invalid values are never saved: the window stays open to fix them.
        harness.Dialogs.SaveChoice = SaveChangesChoice.Save;
        viewModel.RefreshIntervalText = "abc";
        Assert.False(await viewModel.ConfirmPendingChangesAsync());

        viewModel.RefreshIntervalText = "30";
        Assert.True(await viewModel.ConfirmPendingChangesAsync());
        Assert.Equal(30, harness.ReadSettings()["ParentalControl"]!["RefreshIntervalMinutes"]!.GetValue<int>());
        Assert.Equal(4, harness.Dialogs.SaveQuestions);
    }

    [Fact]
    public async Task Save_FollowsTheProtectionUntilItAppliesTheSettings()
    {
        using var harness = new ViewModelHarness();
        harness.Scheduler.Installation = ProtectionInstallation.Service;
        var statusFile = new ServiceStatusFile(InstallationPaths.ResolveStatusPath(harness.SettingsPath));
        var savedAt = harness.Now;
        // A status written before the save says nothing about it.
        statusFile.Write(new ServiceStatus
        {
            SettingsLoadedAt = savedAt.AddMinutes(-5),
            SettingsAppliedAt = savedAt.AddMinutes(-4)
        });
        var waits = 0;
        harness.Delay = (_, _) =>
        {
            waits++;
            statusFile.Write(waits == 1
                ? new ServiceStatus { SettingsLoadedAt = savedAt.AddSeconds(1), SettingsAppliedAt = savedAt.AddMinutes(-4) }
                : new ServiceStatus { SettingsLoadedAt = savedAt.AddSeconds(1), SettingsAppliedAt = savedAt.AddSeconds(3) });
            return Task.CompletedTask;
        };
        var viewModel = harness.Create();
        var messages = new List<string>();
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.StatusText))
            {
                messages.Add(viewModel.StatusText);
            }
        };

        viewModel.RefreshIntervalText = "30";
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        await viewModel.PendingApplyConfirmation;

        Assert.Equal(
            new[]
            {
                UiStrings.Get("SavingSettings"),
                UiStrings.Get("SettingsSavedWaiting"),
                UiStrings.Get("SettingsLoadedApplying"),
                string.Format(
                    CultureInfo.CurrentCulture,
                    UiStrings.Get("SettingsApplied"),
                    DisplayTime.TimeOfDay(savedAt.AddSeconds(3)))
            },
            messages);
        Assert.Equal(StatusKind.Success, viewModel.StatusKind);
    }

    [Fact]
    public async Task Save_WarnsWhenTheProtectionNeverConfirms()
    {
        using var harness = new ViewModelHarness();
        harness.Scheduler.Installation = ProtectionInstallation.Task;
        var viewModel = harness.Create();
        var started = harness.Now;

        viewModel.RefreshIntervalText = "30";
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        await viewModel.PendingApplyConfirmation;

        Assert.Equal(StatusKind.Warning, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("SettingsApplyTimeout"), viewModel.StatusText);
        Assert.Equal(TimeSpan.FromMinutes(2), harness.Now - started);
    }

    [Fact]
    public async Task Save_ExplainsThatSlowListDownloadsAreStillRunning()
    {
        using var harness = new ViewModelHarness();
        harness.Scheduler.Installation = ProtectionInstallation.Service;
        // The protection read the new settings but is still downloading the lists.
        new ServiceStatusFile(InstallationPaths.ResolveStatusPath(harness.SettingsPath)).Write(new ServiceStatus
        {
            SettingsLoadedAt = harness.Now.AddSeconds(1),
            SettingsAppliedAt = harness.Now.AddMinutes(-4)
        });
        var viewModel = harness.Create();

        viewModel.RefreshIntervalText = "30";
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        await viewModel.PendingApplyConfirmation;

        Assert.Equal(StatusKind.Info, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("SettingsStillApplying"), viewModel.StatusText);
    }

    [Fact]
    public async Task NewSaveOrActivation_StopsWaitingForThePreviousConfirmation()
    {
        using var harness = new ViewModelHarness();
        harness.Scheduler.Installation = ProtectionInstallation.Service;
        harness.Delay = (_, cancellationToken) => Task.Delay(Timeout.Infinite, cancellationToken);
        var viewModel = harness.Create();

        viewModel.RefreshIntervalText = "30";
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        var first = viewModel.PendingApplyConfirmation;
        Assert.False(first.IsCompleted);

        viewModel.RefreshIntervalText = "40";
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        await first.WaitAsync(TimeSpan.FromSeconds(10));
        var second = viewModel.PendingApplyConfirmation;
        Assert.False(second.IsCompleted);

        await viewModel.ActivateProtectionCommand.ExecuteAsync();
        await second.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(UiStrings.Get("ActivationOk"), viewModel.StatusText);
    }

    [Fact]
    public async Task ApplyConfirmation_ReportsWhenTheProtectionCannotBeQueried()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();
        harness.Scheduler.Failure = new InvalidOperationException("sc.exe unavailable");

        viewModel.RefreshIntervalText = "30";
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        await viewModel.PendingApplyConfirmation;

        Assert.Equal(StatusKind.Warning, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("SettingsApplyUnknown"), viewModel.StatusText);
        Assert.Contains("sc.exe unavailable", viewModel.StatusDetails);
        Assert.Equal(30, harness.ReadSettings()["ParentalControl"]!["RefreshIntervalMinutes"]!.GetValue<int>());
    }

    [Fact]
    public async Task Save_ReloadsInsteadOfOverwritingASettingsFileChangedSinceLoading()
    {
        using var harness = new ViewModelHarness();
        var installedDirectory = Directory.CreateDirectory(harness.Directory.Combine("installed")).FullName;
        var installedPath = Path.Combine(installedDirectory, "appsettings.json");
        harness.ResolveSettingsPath = () =>
            InstallationPaths.ResolveSettingsPath(harness.Directory.Path, installedDirectory);
        var viewModel = harness.Create();
        var local = File.ReadAllText(harness.SettingsPath);

        // The protection is installed from another window: the settings move to the protected folder.
        viewModel.RefreshIntervalText = "30";
        File.Copy(harness.SettingsPath, installedPath);
        await viewModel.SaveSettingsCommand.ExecuteAsync();

        Assert.Equal(local, File.ReadAllText(harness.SettingsPath));
        Assert.Equal(local, File.ReadAllText(installedPath));
        Assert.Equal(installedPath, viewModel.SettingsPath);
        Assert.False(viewModel.HasUnsavedChanges);
        Assert.Equal(StatusKind.Warning, viewModel.StatusKind);
        Assert.Equal(
            string.Format(CultureInfo.CurrentCulture, UiStrings.Get("SettingsChangedOutside"), installedPath),
            viewModel.StatusText);

        // Another program changes the file: its change is kept and shown, also when saving on close.
        viewModel.RefreshIntervalText = "45";
        var changed = JsonNode.Parse(File.ReadAllText(installedPath))!;
        changed["ParentalControl"]!["RefreshIntervalMinutes"] = 90;
        File.WriteAllText(installedPath, changed.ToJsonString());
        harness.Dialogs.SaveChoice = SaveChangesChoice.Save;
        Assert.False(await viewModel.ConfirmPendingChangesAsync());
        Assert.Equal("90", viewModel.RefreshIntervalText);
        Assert.Equal(changed.ToJsonString(), File.ReadAllText(installedPath));

        // A file that cannot be read right now is not taken for a change: the write reports it.
        viewModel.RefreshIntervalText = "50";
        using (new FileStream(installedPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await viewModel.SaveSettingsCommand.ExecuteAsync();
        }
        Assert.Equal(StatusKind.Error, viewModel.StatusKind);
        Assert.True(viewModel.HasUnsavedChanges);
        Assert.Equal(changed.ToJsonString(), File.ReadAllText(installedPath));
    }

    [Fact]
    public async Task ChangingTheProtection_LocksTheSettingsUntilTheCliEnds()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();
        var duringInstall = new List<bool>();
        harness.Scheduler.OnInstall = () =>
        {
            // A change made while the CLI deploys the settings could never be saved there.
            viewModel.RefreshIntervalText = "30";
            duringInstall.AddRange(
            [
                viewModel.CanEditSettings,
                viewModel.IsReadOnly,
                viewModel.SaveSettingsCommand.CanExecute(null),
                viewModel.DiscardChangesCommand.CanExecute(null),
                viewModel.AddCategoryCommand.CanExecute(null),
                viewModel.RefreshStatusCommand.CanExecute(null),
                viewModel.RefreshCurrentPageCommand.CanExecute(null),
                viewModel.DeactivateProtectionCommand.CanExecute(null),
                viewModel.RestartAsAdministratorCommand.CanExecute(null)
            ]);
            harness.Scheduler.Installation = ProtectionInstallation.Task;
        };

        await viewModel.ActivateProtectionCommand.ExecuteAsync();

        Assert.Equal(9, duringInstall.Count);
        Assert.All(duringInstall, Assert.False);
        Assert.True(viewModel.CanEditSettings);
        Assert.True(viewModel.RefreshStatusCommand.CanExecute(null));
        Assert.True(viewModel.DeactivateProtectionCommand.CanExecute(null));
        Assert.Equal(60, harness.ReadSettings()["ParentalControl"]!["RefreshIntervalMinutes"]!.GetValue<int>());
    }

    [Fact]
    public async Task LanguageChange_ReachesTheStatusCheckAlreadyRunning()
    {
        using var harness = new ViewModelHarness();
        harness.Scheduler.Installation = ProtectionInstallation.Service;
        var probe = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Dns.Pending = probe.Task;
        var history = new FakeHistory();
        harness.History = history;
        history.Add(harness.Now.AddMinutes(-5), "casino.example", "gambling");
        var viewModel = harness.Create();
        string? titleShown = null;
        // Like a binding, the title is read while the property change is raised.
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.StateTitle))
            {
                titleShown = viewModel.StateTitle;
            }
        };

        var initialization = viewModel.InitializeAsync();
        viewModel.SelectedLanguage = "en-GB";
        probe.SetResult(true);
        await initialization;

        Assert.Equal("No sites are blocked", titleShown);
        Assert.Equal(new RecentBlockItem("5 min ago", "casino.example", "Gambling"), viewModel.RecentBlocks[0]);
    }

    [Fact]
    public async Task LanguageChange_ReachesTheApplyConfirmationAlreadyRunning()
    {
        using var harness = new ViewModelHarness();
        harness.Scheduler.Installation = ProtectionInstallation.Service;
        var poll = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Delay = (_, cancellationToken) => poll.Task.WaitAsync(cancellationToken);
        var viewModel = harness.Create();
        var savedAt = harness.Now;

        viewModel.RefreshIntervalText = "30";
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        viewModel.SelectedLanguage = "en-GB";
        new ServiceStatusFile(InstallationPaths.ResolveStatusPath(harness.SettingsPath)).Write(new ServiceStatus
        {
            SettingsLoadedAt = savedAt.AddSeconds(1),
            SettingsAppliedAt = savedAt.AddSeconds(2)
        });
        poll.SetResult();
        await viewModel.PendingApplyConfirmation;

        Assert.StartsWith("Settings applied by the protection at ", viewModel.StatusText);
        Assert.Equal(
            string.Format(
                CultureInfo.CurrentCulture,
                UiStrings.Get("SettingsApplied"),
                DisplayTime.TimeOfDay(savedAt.AddSeconds(2))),
            viewModel.StatusText);
    }

    [Theory]
    [InlineData(ProtectionInstallation.None, true, true, ProtectionState.NotInstalled)]
    [InlineData(ProtectionInstallation.Service, false, true, ProtectionState.ServiceUnreachable)]
    [InlineData(ProtectionInstallation.Task, true, false, ProtectionState.NothingSelected)]
    [InlineData(ProtectionInstallation.Service, true, true, ProtectionState.Protected)]
    public async Task InitializeAsync_ReportsTheProtectionState(
        ProtectionInstallation installation,
        bool responding,
        bool blockSomething,
        ProtectionState expected)
    {
        using var harness = new ViewModelHarness();
        if (blockSomething)
        {
            harness.WriteSettings(root =>
                root["ParentalControl"]!["BlockedDomains"] = new JsonArray(JsonValue.Create("example.com")));
        }
        harness.Scheduler.Installation = installation;
        harness.Dns.Responding = responding;
        var viewModel = harness.Create();
        Assert.Equal(ProtectionState.Checking, viewModel.ProtectionState);
        Assert.Equal(UiStrings.Get("ToVerify"), viewModel.InstallationText);
        Assert.Empty(viewModel.StateDetailsText);

        await viewModel.InitializeAsync();

        Assert.Equal(expected, viewModel.ProtectionState);
        Assert.Equal(expected == ProtectionState.NotInstalled, viewModel.ShowActivate);
        Assert.Equal(expected == ProtectionState.ServiceUnreachable, viewModel.ShowCheckAgain);
        Assert.Equal(expected != ProtectionState.ServiceUnreachable, viewModel.ShowRefresh);
        Assert.Equal(expected == ProtectionState.NothingSelected, viewModel.ShowChooseCategories);
        Assert.Equal(expected != ProtectionState.NotInstalled, viewModel.ShowDeactivate);
        Assert.Equal(UiStrings.Get($"State{expected}Title"), viewModel.StateTitle);
        Assert.NotEmpty(viewModel.StateDescription);
        Assert.NotEmpty(viewModel.StateGlyph);
        // What the installation means, not its technical name, which is among the advanced settings.
        Assert.Equal(
            string.Format(
                CultureInfo.CurrentCulture,
                UiStrings.Get(installation == ProtectionInstallation.None ? "StateDetailsChecked" : "StateDetailsInstalled"),
                DisplayTime.TimeOfDay(harness.Now)),
            viewModel.StateDetailsText);
        Assert.Equal(
            expected switch
            {
                ProtectionState.Protected => StatusKind.Success,
                ProtectionState.ServiceUnreachable => StatusKind.Error,
                _ => StatusKind.Warning
            },
            viewModel.StateKind);
        Assert.Equal(
            installation == ProtectionInstallation.None ? null : new IPEndPoint(IPAddress.Loopback, 5300),
            harness.Dns.LastEndpoint);
        Assert.Equal(UiStrings.Get("OverviewNoTopCategory"), viewModel.TopCategoryText);
        Assert.False(viewModel.HasRecentBlocks);
    }

    [Fact]
    public async Task SavingWhatToBlock_UpdatesTheProtectionSummary()
    {
        using var harness = new ViewModelHarness();
        harness.Scheduler.Installation = ProtectionInstallation.Task;
        var viewModel = harness.Create();
        await viewModel.InitializeAsync();
        Assert.Equal(ProtectionState.NothingSelected, viewModel.ProtectionState);
        Assert.Equal(UiStrings.Get("InstallationTask"), viewModel.InstallationText);

        viewModel.Categories.Single(category => category.Name == "adult").Enabled = true;
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        Assert.Equal(ProtectionState.Protected, viewModel.ProtectionState);
        Assert.Equal("1 categoria bloccata", viewModel.StateDescription);

        viewModel.Categories.Single(category => category.Name == "gambling").Enabled = true;
        viewModel.BlockedDomain = "example.com";
        await viewModel.AddBlockedDomainCommand.ExecuteAsync();
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        Assert.Equal("2 categorie bloccate · 1 sito aggiunto a mano", viewModel.StateDescription);

        viewModel.BlockedDomain = "example.org";
        await viewModel.AddBlockedDomainCommand.ExecuteAsync();
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        Assert.Equal("2 categorie bloccate · 2 siti aggiunti a mano", viewModel.StateDescription);

        foreach (var category in viewModel.Categories)
        {
            category.Enabled = false;
        }
        foreach (var site in viewModel.BlockedSites.ToArray())
        {
            await viewModel.RemoveBlockedDomainCommand.ExecuteAsync(site);
        }
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        Assert.Equal(ProtectionState.NothingSelected, viewModel.ProtectionState);
    }

    [Fact]
    public async Task Overview_SummarizesTheLastSevenDays()
    {
        using var harness = new ViewModelHarness();
        var noon = new DateTime(2026, 12, 10, 12, 0, 0);
        harness.Now = new DateTimeOffset(noon, TimeZoneInfo.Local.GetUtcOffset(noon));
        var history = new FakeHistory();
        harness.History = history;
        history.Add(harness.Now.AddMinutes(-5), "casino.example", "gambling");
        history.Add(harness.Now.AddMinutes(-30), "poker.example", "gambling");
        history.Add(harness.Now.AddDays(-2), "lotto.example", "gambling");
        history.Add(harness.Now.AddDays(-3), "adult.example", "adult");
        history.Add(harness.Now.AddDays(-4), "games.example", "configured");
        history.Add(harness.Now.AddDays(-9), "old.example", "adult");
        harness.Scheduler.Installation = ProtectionInstallation.Service;
        var viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Equal(2, viewModel.BlockedToday);
        Assert.Equal(5, viewModel.BlockedThisWeek);
        Assert.Equal("Gioco d'azzardo", viewModel.TopCategoryText);
        Assert.Equal("3 blocchi", viewModel.TopCategoryCountText);
        Assert.True(viewModel.HasRecentBlocks);
        Assert.Equal(5, viewModel.RecentBlocks.Count);
        Assert.Equal(new RecentBlockItem("5 min fa", "casino.example", "Gioco d'azzardo"), viewModel.RecentBlocks[0]);
        Assert.Equal("30 min fa", viewModel.RecentBlocks[1].WhenText);
        Assert.Equal("Aggiunti a mano", viewModel.RecentBlocks[4].CategoryName);
        Assert.All(history.Queries, filter => Assert.True(filter.Blocked));
    }

    [Fact]
    public async Task Activate_SwitchesToTheProtectedSettingsCopy()
    {
        using var harness = new ViewModelHarness();
        var installedDirectory = Directory.CreateDirectory(harness.Directory.Combine("installed")).FullName;
        var installedPath = Path.Combine(installedDirectory, "appsettings.json");
        harness.ResolveSettingsPath = () =>
            InstallationPaths.ResolveSettingsPath(harness.Directory.Path, installedDirectory);
        harness.Scheduler.OnInstall = () =>
        {
            // Simulates the deployment of the settings into the protected directory.
            File.Copy(harness.SettingsPath, installedPath);
            harness.Scheduler.Installation = ProtectionInstallation.Task;
        };
        var viewModel = harness.Create();
        await viewModel.InitializeAsync();
        Assert.Equal(ProtectionState.NotInstalled, viewModel.ProtectionState);

        await viewModel.ActivateProtectionCommand.ExecuteAsync();

        Assert.Equal(installedPath, viewModel.SettingsPath);
        Assert.Equal(ProtectionState.NothingSelected, viewModel.ProtectionState);
        Assert.Equal(StatusKind.Success, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("ActivationOk"), viewModel.StatusText);

        viewModel.RefreshIntervalText = "30";
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        await viewModel.PendingApplyConfirmation;
        var installed = JsonNode.Parse(File.ReadAllText(installedPath))!;
        Assert.Equal(30, installed["ParentalControl"]!["RefreshIntervalMinutes"]!.GetValue<int>());
        Assert.Equal(60, harness.ReadSettings()["ParentalControl"]!["RefreshIntervalMinutes"]!.GetValue<int>());
    }

    [Fact]
    public async Task ProtectionCommands_ReportAFailedCliAndAMissingOne()
    {
        using var harness = new ViewModelHarness();
        harness.Scheduler.ChangeFailure = new CliCommandException("--install-task", 1, "The filter did not answer in 30 seconds.");
        var viewModel = harness.Create();

        await viewModel.ActivateProtectionCommand.ExecuteAsync();
        Assert.Equal(StatusKind.Error, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("ActivationFailed"), viewModel.StatusText);
        // The state is read again: the CLI may have done part of the work.
        Assert.Equal(1, harness.Scheduler.QueryCalls);
        // What the CLI wrote, in English, only in the details.
        Assert.True(viewModel.HasStatusDetails);
        Assert.Contains($"{InstallationLayout.Current.CliExecutableName} --install-task", viewModel.StatusDetails);
        Assert.EndsWith("The filter did not answer in 30 seconds.", viewModel.StatusDetails);
        await viewModel.ShowStatusDetailsCommand.ExecuteAsync();
        Assert.Equal((viewModel.StatusText, viewModel.StatusDetails!), Assert.Single(harness.Dialogs.ShownDetails));

        // Windows returns only the exit code of an elevated command.
        harness.Scheduler.ChangeFailure = new CliCommandException("--install-task", -532462766, "");
        await viewModel.ActivateProtectionCommand.ExecuteAsync();
        Assert.Contains("-532462766 (0xE0434352)", viewModel.StatusDetails);
        Assert.EndsWith(UiStrings.Get("DetailsNoOutput"), viewModel.StatusDetails);

        harness.Scheduler.ChangeFailure = null;
        harness.Scheduler.Failure = new FileNotFoundException("missing", "ParentalControl.exe");
        await viewModel.ActivateProtectionCommand.ExecuteAsync();
        Assert.Equal(StatusKind.Error, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("CliNotFound"), viewModel.StatusText);
        Assert.False(viewModel.HasStatusDetails);

        harness.Dialogs.ConfirmAnswer = true;
        await viewModel.DeactivateProtectionCommand.ExecuteAsync();
        Assert.Equal(UiStrings.Get("CliNotFound"), viewModel.StatusText);

        harness.Scheduler.Failure = new InvalidOperationException("schtasks unavailable");
        await viewModel.InitializeAsync();
        Assert.Equal(UiStrings.Get("StatusCheckFailed"), viewModel.StatusText);
        Assert.Equal("System.InvalidOperationException: schtasks unavailable", viewModel.StatusDetails);
    }

    // While the CLI works, the state panel says so in place of its actions, which wait.
    [Fact]
    public async Task ChangingTheProtection_ShowsTheWaitInTheStatePanel()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();
        await viewModel.InitializeAsync();
        var during = new List<(bool Busy, string Title, string Description, bool Activate, bool Refresh, bool Editable)>();
        harness.Scheduler.OnInstall = () => during.Add((
            viewModel.IsChangingProtection, viewModel.StateTitle, viewModel.StateDescription,
            viewModel.ShowActivate, viewModel.ShowRefresh, viewModel.CanEditSettings));

        await viewModel.ActivateProtectionCommand.ExecuteAsync();

        Assert.Equal(
            (true, UiStrings.Get("Activating"), UiStrings.Get("ChangingProtectionHint"), false, false, false),
            Assert.Single(during));
        Assert.False(viewModel.IsChangingProtection);
        Assert.Equal(StatusKind.Success, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("ActivationOk"), viewModel.StatusText);
        Assert.False(viewModel.HasStatusDetails);
    }

    [Fact]
    public async Task ActivateAndDeactivate_AskBeforeLosingChangesOrTheProtection()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();
        viewModel.RefreshIntervalText = "30";

        await viewModel.ActivateProtectionCommand.ExecuteAsync();
        Assert.Equal(0, harness.Scheduler.InstallCalls);

        harness.Scheduler.Installation = ProtectionInstallation.Service;
        await viewModel.InitializeAsync();
        await viewModel.DeactivateProtectionCommand.ExecuteAsync();
        Assert.Equal(0, harness.Scheduler.RemoveCalls);
        Assert.Equal(UiStrings.Get("DeactivateTitle"), Assert.Single(harness.Dialogs.Confirmations));

        harness.Dialogs.ConfirmAnswer = true;
        harness.Dialogs.SaveChoice = SaveChangesChoice.Discard;
        harness.Scheduler.OnRemove = () => harness.Scheduler.Installation = ProtectionInstallation.None;
        await viewModel.DeactivateProtectionCommand.ExecuteAsync();
        Assert.Equal(1, harness.Scheduler.RemoveCalls);
        Assert.False(viewModel.HasUnsavedChanges);
        Assert.Equal(ProtectionState.NotInstalled, viewModel.ProtectionState);
        Assert.Equal(StatusKind.Success, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("DeactivationOk"), viewModel.StatusText);

        harness.Scheduler.ChangeFailure = new CliCommandException("--uninstall-service", 1, "");
        await viewModel.DeactivateProtectionCommand.ExecuteAsync();
        Assert.Equal(StatusKind.Error, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("DeactivationFailed"), viewModel.StatusText);
    }

    [Fact]
    public async Task ChooseCategories_ProposesTheRecommendedOnesForConfirmation()
    {
        using var harness = new ViewModelHarness();
        var original = File.ReadAllText(harness.SettingsPath);
        var viewModel = harness.Create();

        await viewModel.ChooseCategoriesCommand.ExecuteAsync();

        Assert.Equal((int)AppPage.Protection, viewModel.SelectedPageIndex);
        Assert.Equal(
            new[] { "adult", "gambling", "malware", "fakenews" },
            viewModel.Categories.Where(category => category.Enabled).Select(category => category.Name));
        Assert.Equal("4 di 6 attive", viewModel.CategoryCountText);
        Assert.True(viewModel.HasUnsavedChanges);
        Assert.Equal(original, File.ReadAllText(harness.SettingsPath));
        Assert.Equal(UiStrings.Get("RecommendedApplied"), viewModel.StatusText);

        await viewModel.UseRecommendedCommand.ExecuteAsync();
        Assert.Equal(UiStrings.Get("RecommendedAlreadyActive"), viewModel.StatusText);
    }

    [Fact]
    public async Task ChooseCategories_WithoutRightsOrRecommendedCategories()
    {
        using var harness = new ViewModelHarness { CanModify = false };
        var readOnly = harness.Create();
        await readOnly.ChooseCategoriesCommand.ExecuteAsync();
        Assert.Equal((int)AppPage.Protection, readOnly.SelectedPageIndex);
        Assert.False(readOnly.HasUnsavedChanges);

        harness.CanModify = true;
        harness.WriteSettings(root => root["ParentalControl"]!["CategoryLists"] = new JsonObject
        {
            ["School"] = new JsonObject
            {
                ["Enabled"] = false,
                ["Urls"] = new JsonArray(JsonValue.Create("https://lists.example/school.txt"))
            }
        });
        var custom = harness.Create();
        await custom.UseRecommendedCommand.ExecuteAsync();
        Assert.Equal(StatusKind.Warning, custom.StatusKind);
        Assert.Equal(UiStrings.Get("RecommendedUnavailable"), custom.StatusText);
    }

    [Fact]
    public async Task Categories_KeepPredefinedKeysAndValidateCustomNames()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();
        var focus = new List<string>();
        viewModel.FocusRequested += (_, element) => focus.Add(element);

        Assert.Equal(
            new[] { "adult", "gambling", "malware", "fakenews", "social", "tracking" },
            viewModel.Categories.Select(category => category.Name));
        var gambling = viewModel.Categories[1];
        Assert.True(gambling.IsPredefined);
        Assert.True(gambling.IsRecommended);
        Assert.Equal("Gioco d'azzardo", gambling.DisplayName);
        Assert.Equal(UiStrings.Get("CategoryDescription.gambling"), gambling.Description);
        Assert.Equal("1 elenco", gambling.SourceCountText);
        Assert.False(viewModel.Categories.Single(category => category.Name == "social").IsRecommended);
        Assert.Same(viewModel.Categories[0], viewModel.SelectedCategory);
        Assert.False(viewModel.RemoveCategoryCommand.CanExecute(null));

        await viewModel.AddCategoryCommand.ExecuteAsync();
        var first = viewModel.SelectedCategory!;
        Assert.True(first.IsCustom);
        Assert.Equal("Nuova categoria", first.Name);
        Assert.Equal("CategoryNameBox", focus[^1]);
        Assert.True(viewModel.RemoveCategoryCommand.CanExecute(null));
        await viewModel.AddCategoryCommand.ExecuteAsync();
        var second = viewModel.SelectedCategory!;
        Assert.Equal("Nuova categoria 2", second.Name);

        second.Name = "nuova CATEGORIA";
        Assert.Equal(UiStrings.Get("ValidationCategoryNameTaken"), second[nameof(CategorySettingViewModel.Name)]);
        second.Name = "Gambling";
        Assert.Equal(UiStrings.Get("ValidationCategoryNameReserved"), second[nameof(CategorySettingViewModel.Name)]);
        second.Name = "School: homework";
        Assert.Equal(UiStrings.Get("ValidationCategoryNameFormat"), second[nameof(CategorySettingViewModel.Name)]);
        second.Name = "School";
        second.Enabled = true;
        Assert.Equal(UiStrings.Get("ValidationCategoryNoSources"), second[nameof(CategorySettingViewModel.UrlsText)]);
        second.UrlsText = "https://lists.example/school.txt\r\n\r\n https://lists.example/more.txt ";
        Assert.Equal("2 elenchi", second.SourceCountText);
        Assert.Equal(UiStrings.Get("ToggleOn"), second.StateText);
        Assert.Empty(second.ValidationErrors);

        viewModel.SelectedCategory = first;
        await viewModel.RemoveCategoryCommand.ExecuteAsync();
        Assert.DoesNotContain(first, viewModel.Categories);
        Assert.Same(second, viewModel.SelectedCategory);

        await viewModel.SaveSettingsCommand.ExecuteAsync();
        var lists = harness.ReadSettings()["ParentalControl"]!["CategoryLists"]!.AsObject();
        Assert.Equal(2, lists["School"]!["Urls"]!.AsArray().Count);
        Assert.False(lists.ContainsKey("Nuova categoria"));

        // A renamed custom category is one change, saved under its new name only.
        viewModel.Categories.Single(category => category.Name == "School").Name = "Homework";
        Assert.Equal("1 modifica non salvata: Homework", viewModel.UnsavedChangesText);
        await viewModel.SaveSettingsCommand.ExecuteAsync();
        lists = harness.ReadSettings()["ParentalControl"]!["CategoryLists"]!.AsObject();
        Assert.True(lists.ContainsKey("Homework"));
        Assert.False(lists.ContainsKey("School"));

        // Predefined categories can never be removed.
        viewModel.SelectedCategory = viewModel.Categories[0];
        await viewModel.RemoveCategoryCommand.ExecuteAsync();
        Assert.Equal(7, viewModel.Categories.Count);
    }

    [Fact]
    public async Task BlockedSites_AreNormalizedDeduplicatedAndRemovable()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();
        var focus = new List<string>();
        viewModel.FocusRequested += (_, element) => focus.Add(element);
        Assert.False(viewModel.HasBlockedSites);

        viewModel.BlockedDomain = "not a site";
        await viewModel.AddBlockedDomainCommand.ExecuteAsync();
        Assert.Equal(StatusKind.Error, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("ValidationDomain"), viewModel.StatusText);
        Assert.Equal("BlockedDomainBox", focus[^1]);
        Assert.Equal("not a site", viewModel.BlockedDomain);

        // A pasted address blocks its host name.
        viewModel.BlockedDomain = "https://www.Example.com/page?id=1";
        await viewModel.AddBlockedDomainCommand.ExecuteAsync();
        var site = Assert.Single(viewModel.BlockedSites);
        Assert.Equal("www.example.com", site.Domain);
        Assert.Equal("Rimuovi www.example.com", site.RemoveLabel);
        Assert.Equal("", viewModel.BlockedDomain);
        Assert.True(viewModel.HasBlockedSites);

        viewModel.BlockedDomain = "WWW.EXAMPLE.COM.";
        await viewModel.AddBlockedDomainCommand.ExecuteAsync();
        Assert.Single(viewModel.BlockedSites);
        Assert.Equal(
            string.Format(CultureInfo.CurrentCulture, UiStrings.Get("SiteAlreadyBlocked"), "www.example.com"),
            viewModel.StatusText);

        await viewModel.RemoveBlockedDomainCommand.ExecuteAsync("www.example.com");
        Assert.Single(viewModel.BlockedSites);
        await viewModel.RemoveBlockedDomainCommand.ExecuteAsync(site);
        Assert.Empty(viewModel.BlockedSites);
        Assert.False(viewModel.HasUnsavedChanges);
    }

    [Fact]
    public async Task AdvancedSettings_CanBeBrowsedAndRestoredToTheDefaults()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();

        harness.Dialogs.SaveFilePath = @"D:\data\history.db";
        await viewModel.BrowseDatabaseCommand.ExecuteAsync();
        Assert.Equal(@"D:\data\history.db", viewModel.DatabasePath);
        Assert.Equal("tracking.db", harness.Dialogs.LastFileName);
        Assert.Equal(harness.Directory.Path, harness.Dialogs.LastInitialDirectory);
        // An existing database may be chosen: no overwrite warning.
        Assert.False(harness.Dialogs.LastConfirmOverwrite);

        viewModel.DatabasePath = "relative.db";
        harness.Dialogs.SaveFilePath = null;
        await viewModel.BrowseDatabaseCommand.ExecuteAsync();
        Assert.Equal("relative.db", viewModel.DatabasePath);
        Assert.Null(harness.Dialogs.LastInitialDirectory);

        harness.Dialogs.FolderPath = @"D:\backups";
        await viewModel.BrowseBackupDirectoryCommand.ExecuteAsync();
        Assert.Equal(@"D:\backups", viewModel.BackupDirectory);
        Assert.Equal(harness.Directory.Combine("backups"), harness.Dialogs.LastInitialDirectory);
        harness.Dialogs.FolderPath = null;
        await viewModel.BrowseBackupDirectoryCommand.ExecuteAsync();
        Assert.Equal(@"D:\backups", viewModel.BackupDirectory);

        viewModel.UpstreamDns = "9.9.9.9";
        viewModel.BackupCountText = "9";
        viewModel.RefreshIntervalText = "30";
        await viewModel.RestoreDefaultsCommand.ExecuteAsync();
        var defaults = new TrackingOptions();
        Assert.Equal(defaults.UpstreamDns, viewModel.UpstreamDns);
        Assert.Equal(defaults.DatabasePath, viewModel.DatabasePath);
        Assert.Equal(defaults.BackupDirectory, viewModel.BackupDirectory);
        Assert.Equal("7", viewModel.BackupCountText);
        // The general section is not part of the advanced defaults.
        Assert.Equal("30", viewModel.RefreshIntervalText);
        Assert.Equal(UiStrings.Get("DefaultsRestored"), viewModel.StatusText);
    }

    [Fact]
    public void Language_IsAPersonalPreferenceThatNeverChangesTheSettingsFile()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();
        var raised = new List<string?>();
        viewModel.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var userTexts = new List<string?>();
        viewModel.Users[0].PropertyChanged += (_, e) => userTexts.Add(e.PropertyName);

        viewModel.SelectedLanguage = "en-GB";

        Assert.Equal("en-GB", new UserPreferences(harness.PreferencesPath).ReadLanguage());
        Assert.Equal("it-IT", harness.ReadSettings()["ParentalControl"]!["Ui"]!["Language"]!.GetValue<string>());
        Assert.Contains(string.Empty, raised);
        Assert.Equal("Gambling", viewModel.Categories.Single(category => category.Name == "gambling").DisplayName);
        Assert.Equal("Last 30 days", viewModel.SelectedHistoryPeriod!.DisplayName);
        Assert.Equal("All categories", viewModel.HistoryCategoryOptions[0].DisplayName);
        Assert.Equal("All users", viewModel.HistoryUserOptions[0].DisplayName);
        Assert.Equal("Filter according to who is using the computer", viewModel.SelectedUserFilterMode!.DisplayName);
        Assert.Equal("Filtered", viewModel.Users[0].StateText);
        Assert.Contains(nameof(UserAccountViewModel.StateText), userTexts);
        Assert.Equal("Checking the protection", viewModel.StateTitle);

        raised.Clear();
        viewModel.SelectedLanguage = "EN-gb";
        Assert.Empty(raised);

        // The same user finds the chosen language again; the command line wins over it.
        Assert.Equal("en-GB", harness.Create().SelectedLanguage);
        harness.StartupLanguage = "fr-FR";
        Assert.Equal("fr-FR", harness.Create().SelectedLanguage);
        Assert.Equal("Vue d'ensemble", UiStrings.Get("NavOverview"));
    }

    [Fact]
    public void PersonalPreferences_ThatCannotBeSavedOnlyWarn()
    {
        using var harness = new ViewModelHarness();
        // A file where the profile folder should be makes saving the preference fail.
        File.WriteAllText(harness.Directory.Combine("profile"), "");
        var viewModel = harness.Create();

        viewModel.SelectedLanguage = "es-ES";

        Assert.Equal("es-ES", viewModel.SelectedLanguage);
        Assert.Equal(StatusKind.Warning, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("LanguageNotSaved"), viewModel.StatusText);
        Assert.True(viewModel.HasStatusDetails);

        viewModel.SelectedTheme = viewModel.ThemeOptions[^1];

        Assert.Equal(AppTheme.Dark, harness.Theme.Applied[^1]);
        Assert.Equal(UiStrings.Get("ThemeNotSaved"), viewModel.StatusText);
        Assert.True(viewModel.HasStatusDetails);
    }

    [Fact]
    public void Theme_FollowsWindowsUntilTheUserChoosesOne()
    {
        // Personal like the language: it can be chosen without administrator rights.
        using var harness = new ViewModelHarness { CanModify = false, StartupLanguage = "it-IT" };
        new UserPreferences(harness.PreferencesPath).SaveLanguage("fr-FR");
        harness.Theme.IsSystemDark = true;
        var viewModel = harness.Create();

        Assert.Equal(nameof(ThemeChoice.System), viewModel.SelectedTheme.Key);
        Assert.Equal([AppTheme.Dark], harness.Theme.Applied);

        // Windows switches to the light mode while the window is open; other changes of the
        // Windows settings leave the colours alone.
        harness.Theme.ChangeSystemTheme(dark: false);
        harness.Theme.ChangeSystemTheme(dark: false);
        Assert.Equal([AppTheme.Dark, AppTheme.Light], harness.Theme.Applied);

        viewModel.SelectedTheme = viewModel.ThemeOptions.Single(option => option.Key == nameof(ThemeChoice.Dark));
        harness.Theme.ChangeSystemTheme(dark: false);
        Assert.Equal([AppTheme.Dark, AppTheme.Light, AppTheme.Dark], harness.Theme.Applied);
        Assert.False(viewModel.HasUnsavedChanges);

        // The list choosing again the theme shown changes nothing.
        var raised = new List<string?>();
        viewModel.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        viewModel.SelectedTheme = viewModel.ThemeOptions[^1];
        Assert.Empty(raised);

        // Saved next to the language for the same user, who finds it again; the command line
        // wins over it.
        var preferences = new UserPreferences(harness.PreferencesPath);
        Assert.Equal(nameof(ThemeChoice.Dark), preferences.ReadTheme());
        Assert.Equal("fr-FR", preferences.ReadLanguage());
        Assert.Equal(nameof(ThemeChoice.Dark), harness.Create().SelectedTheme.Key);
        harness.StartupTheme = " light ";
        Assert.Equal(nameof(ThemeChoice.Light), harness.Create().SelectedTheme.Key);
    }

    [Fact]
    public async Task History_LoadsWhenOpenedAndAppliesEveryFilterAtOnce()
    {
        using var harness = new ViewModelHarness();
        var history = new FakeHistory();
        harness.History = history;
        history.Add(harness.Now.AddHours(-2), "casino.example", "gambling");
        history.Add(harness.Now.AddDays(-3), "adult.example", "adult");
        history.Add(harness.Now.AddDays(-10), "games.example", "configured");
        var viewModel = harness.Create();
        Assert.Empty(history.Queries);

        viewModel.SelectedPageIndex = (int)AppPage.History;
        await viewModel.PendingHistoryRefresh;

        Assert.Equal(3, viewModel.History.Count);
        Assert.Equal("3 blocchi", viewModel.HistoryResultText);
        Assert.Equal("Pagina 1 di 1", viewModel.HistoryPageText);
        Assert.Same(viewModel.History[0], viewModel.SelectedHistoryItem);
        Assert.Equal("Gioco d'azzardo", viewModel.SelectedHistoryItem!.CategoryName);
        Assert.Equal(
            new[] { "", "adult", "gambling", "configured" },
            viewModel.HistoryCategoryOptions.Select(option => option.Key));
        Assert.Equal("Aggiunti a mano", viewModel.HistoryCategoryOptions[3].DisplayName);
        Assert.True(history.Queries[^1].Blocked);
        Assert.Equal(harness.Now.AddDays(-30), history.Queries[^1].SinceUtc);

        viewModel.SelectedHistoryCategory = viewModel.HistoryCategoryOptions[1];
        await viewModel.PendingHistoryRefresh;
        Assert.Equal("adult", history.Queries[^1].Category);
        Assert.Equal("adult.example", Assert.Single(viewModel.History).Domain);

        viewModel.SelectedHistoryPeriod = viewModel.HistoryPeriodOptions.Single(option => option.Key == "24h");
        await viewModel.PendingHistoryRefresh;
        Assert.False(viewModel.HasHistory);
        Assert.Equal(UiStrings.Get("HistoryEmptyFiltered"), viewModel.HistoryEmptyText);
        Assert.Null(viewModel.SelectedHistoryItem);

        await viewModel.ResetHistoryFiltersCommand.ExecuteAsync();
        Assert.Equal(3, viewModel.History.Count);
        Assert.Equal("30d", viewModel.SelectedHistoryPeriod!.Key);
        Assert.Equal("", viewModel.SelectedHistoryCategory!.Key);
        Assert.Equal(UiStrings.Get("HistoryEmpty"), viewModel.HistoryEmptyText);

        // Categories blocked while the window is open join the filter in their place.
        history.Add(harness.Now.AddMinutes(-1), "school.example", "School");
        history.Add(harness.Now.AddMinutes(-2), "virus.example", "malware");
        await viewModel.RefreshHistoryCommand.ExecuteAsync();
        Assert.Equal(
            new[] { "", "adult", "gambling", "malware", "configured", "School" },
            viewModel.HistoryCategoryOptions.Select(option => option.Key));

        // Dates only matter, and only refresh, for the custom period.
        var queries = history.Queries.Count;
        viewModel.HistoryDateFrom = DateTime.Today.AddDays(-1);
        Assert.Equal(queries, history.Queries.Count);
        viewModel.SelectedHistoryPeriod = viewModel.HistoryPeriodOptions.Single(option => option.Key == "custom");
        Assert.True(viewModel.IsCustomPeriod);
        var from = new DateTime(2026, 12, 8);
        var to = new DateTime(2026, 12, 5);
        viewModel.HistoryDateFrom = from;
        viewModel.HistoryDateTo = to;
        await viewModel.PendingHistoryRefresh;
        // Reversed dates are swapped instead of returning nothing.
        Assert.Equal(new DateTimeOffset(to, TimeZoneInfo.Local.GetUtcOffset(to)).ToUniversalTime(), history.Queries[^1].SinceUtc);
        Assert.Equal(
            new DateTimeOffset(from.AddDays(1), TimeZoneInfo.Local.GetUtcOffset(from.AddDays(1))).ToUniversalTime().AddTicks(-1),
            history.Queries[^1].UntilUtc);
    }

    [Fact]
    public async Task History_SearchWaitsUntilTheUserPausesTyping()
    {
        using var harness = new ViewModelHarness();
        var history = new FakeHistory();
        harness.History = history;
        history.Add(harness.Now.AddHours(-1), "casino.example", "gambling");
        history.Add(harness.Now.AddHours(-2), "adult.example", "adult");
        var pause = new TaskCompletionSource();
        harness.Delay = (_, cancellationToken) => pause.Task.WaitAsync(cancellationToken);
        var viewModel = harness.Create();
        viewModel.SelectedPageIndex = (int)AppPage.History;
        await viewModel.PendingHistoryRefresh;
        history.Queries.Clear();

        viewModel.HistoryDomainFilter = "c";
        var firstKey = viewModel.PendingHistoryRefresh;
        viewModel.HistoryDomainFilter = "casino";
        await firstKey;
        Assert.Empty(history.Queries);

        pause.SetResult();
        await viewModel.PendingHistoryRefresh;
        Assert.Equal("casino", Assert.Single(history.Queries).Domain);
        Assert.Equal("casino.example", Assert.Single(viewModel.History).Domain);
    }

    [Fact]
    public async Task History_IgnoresTheResultsOfAReplacedFilter()
    {
        using var harness = new ViewModelHarness();
        var history = new FakeHistory();
        harness.History = history;
        history.Add(harness.Now.AddHours(-1), "casino.example", "gambling");
        history.Add(harness.Now.AddHours(-2), "adult.example", "adult");
        var slowQuery = new TaskCompletionSource();
        history.BeforeQuery = filter => filter.Domain is null ? slowQuery.Task : Task.CompletedTask;
        var viewModel = harness.Create();

        viewModel.SelectedPageIndex = (int)AppPage.History;
        var replaced = viewModel.PendingHistoryRefresh;
        viewModel.HistoryDomainFilter = "adult";
        await viewModel.PendingHistoryRefresh;
        slowQuery.SetResult();
        await replaced;

        Assert.Equal("adult.example", Assert.Single(viewModel.History).Domain);
    }

    [Fact]
    public async Task History_PagesThroughTheResults()
    {
        using var harness = new ViewModelHarness();
        var history = new FakeHistory();
        harness.History = history;
        for (var index = 0; index < 60; index++)
        {
            history.Add(harness.Now.AddMinutes(-index - 1), $"site{index}.example", "gambling");
        }
        var viewModel = harness.Create();
        viewModel.SelectedPageIndex = (int)AppPage.History;
        await viewModel.PendingHistoryRefresh;
        Assert.Equal("Pagina 1 di 3", viewModel.HistoryPageText);
        Assert.False(viewModel.PreviousHistoryPageCommand.CanExecute(null));
        Assert.True(viewModel.NextHistoryPageCommand.CanExecute(null));

        await viewModel.NextHistoryPageCommand.ExecuteAsync();
        await viewModel.NextHistoryPageCommand.ExecuteAsync();
        Assert.Equal(3, viewModel.HistoryPage);
        Assert.Equal(10, viewModel.History.Count);
        Assert.False(viewModel.NextHistoryPageCommand.CanExecute(null));
        await viewModel.NextHistoryPageCommand.ExecuteAsync();
        Assert.Equal(3, viewModel.HistoryPage);

        await viewModel.PreviousHistoryPageCommand.ExecuteAsync();
        Assert.Equal("Pagina 2 di 3", viewModel.HistoryPageText);
        Assert.Equal("site25.example", viewModel.History[0].Domain);

        // When the history shrinks, the last page that still exists is shown.
        history.Records.RemoveRange(5, 55);
        await viewModel.RefreshCurrentPageCommand.ExecuteAsync();
        Assert.Equal(1, viewModel.HistoryPage);
        Assert.Equal(5, viewModel.History.Count);
        await viewModel.PreviousHistoryPageCommand.ExecuteAsync();
        Assert.Equal(1, viewModel.HistoryPage);
    }

    [Fact]
    public async Task History_ExportsTheFilteredBlocks()
    {
        using var harness = new ViewModelHarness();
        var history = new FakeHistory();
        harness.History = history;
        history.Add(harness.Now.AddHours(-1), "casino.example", "gambling");
        history.Add(harness.Now.AddHours(-2), "adult.example", "adult");
        var viewModel = harness.Create();

        await viewModel.ExportHistoryCommand.ExecuteAsync();
        Assert.Equal(0, history.Exports);

        var exportPath = harness.Directory.Combine("export.csv");
        harness.Dialogs.SaveFilePath = exportPath;
        viewModel.HistoryDomainFilter = "casino";
        await viewModel.ExportHistoryCommand.ExecuteAsync();

        Assert.StartsWith("parentalcontrol-blocks-", harness.Dialogs.LastFileName);
        Assert.True(harness.Dialogs.LastConfirmOverwrite);
        var csv = File.ReadAllText(exportPath);
        Assert.Contains("\"casino.example\",\"gambling\",\"Gioco d'azzardo\"", csv);
        Assert.DoesNotContain("adult.example", csv);
        Assert.Equal(StatusKind.Success, viewModel.StatusKind);
        Assert.Equal(
            string.Format(CultureInfo.CurrentCulture, UiStrings.Get("HistoryExported"), 1, exportPath),
            viewModel.StatusText);
    }

    [Fact]
    public async Task History_FiltersAndExportsTheBlocksOfOneUser()
    {
        using var harness = new ViewModelHarness();
        var history = new FakeHistory();
        harness.History = history;
        history.Add(harness.Now.AddHours(-1), "casino.example", "gambling", FakeAccounts.ChildSid, "Marco");
        history.Add(harness.Now.AddHours(-2), "adult.example", "adult", "S-1-5-21-100-200-300-1003", "Giulia");
        history.Add(harness.Now.AddHours(-3), "old.example", "adult");
        var viewModel = harness.Create();
        viewModel.SelectedPageIndex = (int)AppPage.History;
        await viewModel.PendingHistoryRefresh;

        Assert.Equal(
            ["Tutti gli utenti", "Giulia", "Marco"],
            viewModel.HistoryUserOptions.Select(option => option.DisplayName));
        Assert.Equal("Marco", viewModel.History[0].UserText);
        Assert.Equal("Non registrato", viewModel.History[2].UserText);

        viewModel.SelectedHistoryUser = viewModel.HistoryUserOptions[2];
        await viewModel.PendingHistoryRefresh;
        Assert.Equal(FakeAccounts.ChildSid, history.Queries[^1].UserSid);
        Assert.Equal("casino.example", Assert.Single(viewModel.History).Domain);

        // A renamed account keeps its filter and shows its latest name.
        history.Add(harness.Now.AddMinutes(-1), "poker.example", "gambling", FakeAccounts.ChildSid, "Marco R.");
        await viewModel.RefreshHistoryCommand.ExecuteAsync();
        Assert.Equal("Marco R.", viewModel.SelectedHistoryUser.DisplayName);
        Assert.Equal(3, viewModel.HistoryUserOptions.Count);

        var exportPath = harness.Directory.Combine("export.csv");
        harness.Dialogs.SaveFilePath = exportPath;
        await viewModel.ExportHistoryCommand.ExecuteAsync();
        var csv = await File.ReadAllTextAsync(exportPath);
        Assert.Contains("\"poker.example\",\"gambling\",\"Gioco d'azzardo\",\"Marco R.\"", csv);
        Assert.Contains("\"casino.example\",\"gambling\",\"Gioco d'azzardo\",\"Marco\"", csv);
        Assert.DoesNotContain("adult.example", csv);

        // The user filter alone can hide every block.
        history.Records.RemoveAll(record => record.UserSid == FakeAccounts.ChildSid);
        await viewModel.RefreshHistoryCommand.ExecuteAsync();
        Assert.False(viewModel.HasHistory);
        Assert.Equal(UiStrings.Get("HistoryEmptyFiltered"), viewModel.HistoryEmptyText);
    }

    [Fact]
    public async Task History_ReportsAnUnreadableDatabase()
    {
        using var harness = new ViewModelHarness();
        harness.History = new FakeHistory { Failure = new IOException("database is locked") };
        var viewModel = harness.Create();

        viewModel.SelectedPageIndex = (int)AppPage.History;
        await viewModel.PendingHistoryRefresh;

        Assert.Equal(StatusKind.Error, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("HistoryLoadError"), viewModel.StatusText);
        Assert.Equal("System.IO.IOException: database is locked", viewModel.StatusDetails);
    }

    [Fact]
    public async Task Maintenance_ReportsEachOutcomeAndConfirmsTheDeletion()
    {
        using var harness = new ViewModelHarness();
        var maintenance = new FakeMaintenance { IntegrityResult = false };
        harness.Maintenance = maintenance;
        // Deleting the history refreshes the overview: keep the fake database file out of it.
        harness.History = new FakeHistory();
        var viewModel = harness.Create();
        Assert.Equal(UiStrings.Get("DatabaseMissing"), viewModel.DatabaseInfoText);

        File.WriteAllBytes(harness.Directory.Combine("tracking.db"), new byte[2048]);
        await viewModel.IntegrityCommand.ExecuteAsync();
        Assert.Equal(StatusKind.Warning, viewModel.StatusKind);
        Assert.Equal(UiStrings.Get("IntegrityInvalid"), viewModel.StatusText);
        Assert.StartsWith(harness.Directory.Combine("tracking.db") + " · 2 KB · ", viewModel.DatabaseInfoText);

        maintenance.IntegrityResult = true;
        await viewModel.IntegrityCommand.ExecuteAsync();
        Assert.Equal(UiStrings.Get("IntegrityOk"), viewModel.StatusText);

        await viewModel.BackupCommand.ExecuteAsync();
        Assert.Contains(maintenance.BackupPath, viewModel.StatusText);

        foreach (var (result, key, kind) in new[]
                 {
                     (SQLiteRecoveryResult.Restored, "RepairRestored", StatusKind.Success),
                     (SQLiteRecoveryResult.Recreated, "RepairRecreated", StatusKind.Warning),
                     (SQLiteRecoveryResult.Repaired, "RepairOk", StatusKind.Success)
                 })
        {
            maintenance.RepairResult = result;
            await viewModel.RepairCommand.ExecuteAsync();
            Assert.Equal(UiStrings.Get(key), viewModel.StatusText);
            Assert.Equal(kind, viewModel.StatusKind);
        }

        await viewModel.ResetCommand.ExecuteAsync();
        Assert.Equal(0, maintenance.ResetCalls);
        Assert.Equal(UiStrings.Get("ResetTitle"), Assert.Single(harness.Dialogs.Confirmations));

        harness.Dialogs.ConfirmAnswer = true;
        await viewModel.ResetCommand.ExecuteAsync();
        Assert.Equal(1, maintenance.ResetCalls);
        Assert.Equal(UiStrings.Get("ResetOk"), viewModel.StatusText);
    }

    [Fact]
    public async Task Maintenance_WorksOnARealTemporaryDatabase()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();

        await viewModel.IntegrityCommand.ExecuteAsync();
        Assert.Equal(UiStrings.Get("IntegrityOk"), viewModel.StatusText);

        await viewModel.BackupCommand.ExecuteAsync();
        Assert.Equal(StatusKind.Success, viewModel.StatusKind);
        Assert.Single(Directory.GetFiles(harness.Directory.Combine("backups"), "tracking-*.db"));

        await viewModel.RepairCommand.ExecuteAsync();
        Assert.Equal(UiStrings.Get("RepairOk"), viewModel.StatusText);
    }

    [Fact]
    public async Task Navigation_CommandsAndShortcutsOpenTheRightPage()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();
        var focus = new List<string>();
        viewModel.FocusRequested += (_, element) => focus.Add(element);

        await viewModel.NavigateCommand.ExecuteAsync("4");
        Assert.Equal((int)AppPage.Settings, viewModel.SelectedPageIndex);
        await viewModel.NavigateCommand.ExecuteAsync("2");
        Assert.Equal((int)AppPage.Users, viewModel.SelectedPageIndex);
        await viewModel.NavigateCommand.ExecuteAsync(AppPage.Protection);
        Assert.Equal((int)AppPage.Protection, viewModel.SelectedPageIndex);
        await viewModel.NavigateCommand.ExecuteAsync("not a page");
        Assert.Equal((int)AppPage.Protection, viewModel.SelectedPageIndex);
        viewModel.SelectedPageIndex = 9;
        Assert.Equal((int)AppPage.Settings, viewModel.SelectedPageIndex);

        await viewModel.BlockSiteCommand.ExecuteAsync();
        Assert.Equal((int)AppPage.Protection, viewModel.SelectedPageIndex);
        Assert.Equal("BlockedDomainBox", focus[^1]);

        await viewModel.RefreshCurrentPageCommand.ExecuteAsync();
        Assert.Equal(UiStrings.Get("StatusUpdated"), viewModel.StatusText);

        await viewModel.OpenHistoryCommand.ExecuteAsync();
        Assert.Equal((int)AppPage.History, viewModel.SelectedPageIndex);
    }

    // The guide opens in the language of the interface, for the release that built it.
    [Fact]
    public async Task Guide_OpensInTheLanguageOfTheInterface()
    {
        using var harness = new ViewModelHarness();
        var viewModel = harness.Create();

        await viewModel.OpenGuideCommand.ExecuteAsync();
        viewModel.SelectedLanguage = "fr-FR";
        await viewModel.OpenGuideCommand.ExecuteAsync();

        Assert.Equal(
            [
                "https://github.com/morettit/ParentalControl/blob/main/docs/UI.md",
                "https://github.com/morettit/ParentalControl/blob/main/docs/UI.fr.md"
            ],
            harness.Session.OpenedAddresses.Select(address => address.AbsoluteUri));
        Assert.Equal(
            "https://github.com/morettit/ParentalControl/blob/v2.2.0/docs/UI.es.md",
            MainViewModel.GuideAddress("es-ES", "v2.2.0").AbsoluteUri);
        Assert.EndsWith("/main/docs/UI.en.md", MainViewModel.GuideAddress("en-GB", null).AbsoluteUri);

        // Without a browser the message gives the address.
        harness.Session.BrowserOpens = false;
        await viewModel.OpenGuideCommand.ExecuteAsync();
        Assert.Equal(StatusKind.Warning, viewModel.StatusKind);
        Assert.Contains(viewModel.GuideUri.AbsoluteUri, viewModel.StatusText);
    }

    [Fact]
    public async Task CaptureMode_ShowsSampleDataWithoutTouchingTheComputer()
    {
        using var harness = new ViewModelHarness();
        var original = File.ReadAllText(harness.SettingsPath);
        var viewModel = harness.Create();

        viewModel.EnterCaptureMode((int)AppPage.History, expandAdvanced: true);
        await viewModel.InitializeAsync();
        viewModel.HistoryDomainFilter = "casino";

        Assert.True(viewModel.IsCaptureMode);
        Assert.Equal(0, harness.Scheduler.QueryCalls);
        Assert.Null(harness.Dns.LastEndpoint);
        Assert.Equal((int)AppPage.History, viewModel.SelectedPageIndex);
        Assert.True(viewModel.IsAdvancedExpanded);
        Assert.Equal(ProtectionState.Protected, viewModel.ProtectionState);
        Assert.Equal("4 categorie bloccate · 2 siti aggiunti a mano", viewModel.StateDescription);
        Assert.False(viewModel.HasUnsavedChanges);
        Assert.Equal(10, viewModel.History.Count);
        Assert.Equal(87, viewModel.HistoryTotal);
        Assert.Equal(5, viewModel.RecentBlocks.Count);
        Assert.Contains(viewModel.HistoryCategoryOptions, option => option.Key == "configured");
        Assert.Equal("Mamma, Papà, Marco, Giulia", string.Join(", ", viewModel.Users.Select(user => user.Name)));
        Assert.Equal("Il tuo account", viewModel.Users[0].DetailText);
        Assert.Equal(UiStrings.Get("ExemptNoticeSelf"), viewModel.ExemptNoticeText);
        Assert.Equal("Bloccato per: Marco, Giulia.", viewModel.BrowserLockStatusText);
        Assert.Equal("Browser trovati: Chrome, Edge, Firefox, Opera.", viewModel.BrowsersFoundText);
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, UiStrings.Get("BrowserLockUnmanaged"), "Opera"), viewModel.UnmanagedBrowsersText);
        Assert.Equal("Tutti gli utenti, Giulia, Marco", string.Join(", ", viewModel.HistoryUserOptions.Select(option => option.DisplayName)));
        Assert.Equal("Marco", viewModel.History[0].UserText);
        Assert.Equal(original, File.ReadAllText(harness.SettingsPath));
        Assert.Equal(Path.Combine(InstallationLayout.Current.SettingsDirectory, "appsettings.json"), viewModel.SettingsPath);
        Assert.StartsWith(new TrackingOptions().DatabasePath + " · 2,3 MB · ", viewModel.DatabaseInfoText);

        var protection = harness.Create();
        protection.EnterCaptureMode((int)AppPage.Protection, expandAdvanced: false, withPendingChange: true);
        Assert.Equal("1 modifica non salvata: Social network", protection.UnsavedChangesText);
        // Closing the capture window must neither save nor wait for an answer.
        Assert.True(await protection.ConfirmPendingChangesAsync());
        Assert.Equal(0, harness.Dialogs.SaveQuestions);
        Assert.Equal(original, File.ReadAllText(harness.SettingsPath));
    }
}
