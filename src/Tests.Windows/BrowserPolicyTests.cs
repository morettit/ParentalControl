using System.ComponentModel;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;
using ParentalControl.Application;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Platform;
using ParentalControl.Windows;

namespace ParentalControl.Tests;

public sealed class BrowserPolicyTests
{
    private const string ParentSid = "S-1-5-21-100-200-300-1001";
    private const string ChildSid = "S-1-5-21-100-200-300-1002";
    private const string SisterSid = "S-1-5-21-100-200-300-1003";
    private const string FormerSid = "S-1-5-21-100-200-300-1004";
    private const string ChromeKey = @"Software\Policies\Google\Chrome";
    private const string EdgeKey = @"Software\Policies\Microsoft\Edge";
    private const string FirefoxKey = @"Software\Policies\Mozilla\Firefox\DNSOverHTTPS";
    private const string DnsMode = "DnsOverHttpsMode";

    [Theory]
    [InlineData("Microsoft Edge", "Microsoft Edge", "Edge")]
    [InlineData("Google Chrome", "Google Chrome", "Chrome")]
    [InlineData("Chromium", null, "Chromium")]
    [InlineData("Firefox-308046B0AF4A39CB", "Mozilla Firefox", "Firefox")]
    [InlineData("Brave", "Brave", "Brave")]
    [InlineData("Vivaldi.QXEDGEQ", "Vivaldi", "Vivaldi")]
    [InlineData("OperaStable", "Opera Stable", "Opera")]
    [InlineData("Yandex.KHH4GOMTSMNU", " Yandex ", "Yandex")]
    [InlineData(" Waterfox ", null, "Waterfox")]
    [InlineData("IEXPLORE.EXE", "Internet Explorer", null)]
    public void Identify_NamesTheInstalledBrowsers(string keyName, string? displayName, string? expected)
    {
        Assert.Equal(expected, BrowserPolicies.Identify(keyName, displayName));
    }

    [Fact]
    public void Policies_CoverEveryBrowserThatAcceptsThemAndOnlyThoseKeysCanBeRead()
    {
        Assert.All(
            new[] { "Chrome", "edge", "Firefox", "Brave", "Vivaldi", "Chromium" },
            browser => Assert.True(BrowserPolicies.IsManaged(browser)));
        Assert.False(BrowserPolicies.IsManaged("Opera"));
        Assert.False(BrowserPolicies.IsManaged("Yandex"));

        // The account reads its policies but cannot change or delete them; nothing is inherited
        // from Software\Policies, where the account has full control, and SYSTEM owns the keys.
        var security = BrowserPolicies.CreateKeySecurity(ChildSid);
        var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<RegistryAccessRule>()
            .ToArray();
        Assert.Equal("S-1-5-18", security.GetOwner(typeof(SecurityIdentifier))!.Value);
        Assert.True(security.AreAccessRulesProtected);
        Assert.All(rules, rule =>
        {
            Assert.Equal(AccessControlType.Allow, rule.AccessControlType);
            Assert.Equal(InheritanceFlags.ContainerInherit, rule.InheritanceFlags);
        });
        Assert.Equal(
            new Dictionary<string, RegistryRights>
            {
                ["S-1-5-18"] = RegistryRights.FullControl,
                ["S-1-5-32-544"] = RegistryRights.FullControl,
                [ChildSid] = RegistryRights.ReadKey,
                ["S-1-5-12"] = RegistryRights.ReadKey,
                ["S-1-15-2-1"] = RegistryRights.ReadKey
            },
            rules.ToDictionary(rule => rule.IdentityReference.Value, rule => rule.RegistryRights));
    }

    [Fact]
    public void Profile_CreatesOnlyTheMissingKeysAndKeepsTheValueKinds()
    {
        using var hive = new TemporaryRegistryHive();
        hive.Root.CreateSubKey($@"{ChildSid}\Software\Policies").Dispose();
        using var machine = hive.Root.CreateSubKey("Machine");
        var profiles = new RegistryUserProfiles(hive.Root, machine, _ => null);

        using (var profile = profiles.Open(ChildSid)!)
        {
            Assert.Equal(
                [@"Software\Policies\Mozilla", @"Software\Policies\Mozilla\Firefox", FirefoxKey],
                profile.SetValue(FirefoxKey, "Enabled", 0));
            Assert.Empty(profile.SetValue(FirefoxKey, "Locked", 1));
            Assert.Equal([@"Software\Policies\Google", ChromeKey], profile.SetValue(ChromeKey, DnsMode, "off"));
            Assert.Equal(0, profile.GetValue(FirefoxKey, "Enabled"));
            Assert.Equal("off", profile.GetValue(ChromeKey, DnsMode));
            Assert.Null(profile.GetValue(EdgeKey, DnsMode));
        }

        using var firefox = hive.Root.OpenSubKey($@"{ChildSid}\{FirefoxKey}")!;
        Assert.Equal(RegistryValueKind.DWord, firefox.GetValueKind("Locked"));
        using var chrome = hive.Root.OpenSubKey($@"{ChildSid}\{ChromeKey}")!;
        Assert.Equal(RegistryValueKind.String, chrome.GetValueKind(DnsMode));
    }

    [Fact]
    public void Profile_DeletesOnlyTheKeysLeftEmpty()
    {
        using var hive = new TemporaryRegistryHive();
        hive.Root.CreateSubKey(ChildSid).Dispose();
        var unloads = 0;
        using (var profile = new RegistryUserProfile(hive.Root, ChildSid, ChildSid, null, afterDispose: () => unloads++))
        {
            profile.SetValue(FirefoxKey, "Enabled", 0);
            profile.SetValue("Top", "Value", "x");
            // Without a security of its own there is nothing to protect or put back.
            Assert.Null(profile.Protect(FirefoxKey));
            profile.RestoreSecurity(FirefoxKey, "");

            profile.DeleteKeyIfEmpty(FirefoxKey);
            profile.DeleteKeyIfEmpty(@"Software\Policies\Mozilla");
            Assert.Equal(0, profile.GetValue(FirefoxKey, "Enabled"));

            profile.DeleteValue(FirefoxKey, "Enabled");
            profile.DeleteValue(FirefoxKey, "Missing");
            profile.DeleteValue(@"Software\Missing", "Enabled");
            profile.DeleteKeyIfEmpty(FirefoxKey);
            profile.DeleteKeyIfEmpty(@"Software\Missing");
            profile.DeleteValue("Top", "Value");
            profile.DeleteKeyIfEmpty("Top");
            Assert.Equal(0, unloads);
        }

        Assert.Equal(1, unloads);
        using var reopened = hive.Root.OpenSubKey(ChildSid)!;
        Assert.Null(reopened.OpenSubKey(FirefoxKey));
        using var firefox = reopened.OpenSubKey(@"Software\Policies\Mozilla\Firefox");
        Assert.NotNull(firefox);
        Assert.Null(reopened.OpenSubKey("Top"));
    }

    // The protection creates its keys with a security of their own, which a private hive refuses:
    // the refusal comes back as an error, not as a key created without that security.
    [Fact]
    public void Profile_ReportsKeysItCouldNotCreateWithTheirSecurity()
    {
        using var hive = new TemporaryRegistryHive();
        hive.Root.CreateSubKey(ChildSid).Dispose();
        using var profile = new RegistryUserProfile(
            hive.Root,
            ChildSid,
            ChildSid,
            BrowserPolicies.CreateKeySecurity(ChildSid));

        var error = Assert.Throws<Win32Exception>(() => profile.SetValue(ChromeKey, DnsMode, "off"));

        Assert.Equal(5, error.NativeErrorCode);
        Assert.Null(profile.GetValue(ChromeKey, DnsMode));
    }

    [Fact]
    public void Privileges_AreTurnedOnOnlyWhenTheAccountHoldsThem()
    {
        // Every account holds this one, turned on by default.
        Assert.True(ProcessPrivileges.TryEnable("SeChangeNotifyPrivilege"));
        Assert.False(ProcessPrivileges.TryEnable("SeChangeNotifyPrivilege", "SeNoSuchPrivilege"));
    }

    [Fact]
    public void Profiles_ReadTheBrowsersOfTheComputerAndOfEachAccount()
    {
        using var hive = new TemporaryRegistryHive();
        using var machine = hive.Root.CreateSubKey("Machine");
        RegisterBrowser(machine, "Google Chrome", "Google Chrome");
        RegisterBrowser(machine, "Chrome Beta", "Google Chrome Beta");
        RegisterBrowser(machine, "IEXPLORE.EXE", "Internet Explorer");
        RegisterBrowser(machine, "Microsoft Edge", "Microsoft Edge");
        using (var child = hive.Root.CreateSubKey(ChildSid))
        {
            RegisterBrowser(child, "OperaStable", "Opera Stable");
        }
        hive.Root.CreateSubKey(ParentSid).Dispose();
        var profiles = new RegistryUserProfiles(hive.Root, machine, _ => null);

        Assert.Equal(["Chrome", "Edge"], profiles.MachineBrowsers().Order());
        using var childProfile = profiles.Open(ChildSid)!;
        Assert.Equal(["Opera"], childProfile.RegisteredBrowsers());
        using var parentProfile = profiles.Open(ParentSid)!;
        Assert.Empty(parentProfile.RegisteredBrowsers());
    }

    [Theory]
    [InlineData(ChildSid, true)]
    [InlineData("s-1-5-21-100-200-300-1002", true)]
    [InlineData("S-1-12-1-111-222-333-444", true)]
    [InlineData("S-1-5-21-100-200-300-1009", false)]
    [InlineData(".DEFAULT", false)]
    [InlineData("S-1-5-18", false)]
    [InlineData(ChildSid + "_Classes", false)]
    [InlineData(ChildSid + @"\Software", false)]
    public void Profiles_OpenOnlyTheProfilesOfSignedInAccounts(string sid, bool opened)
    {
        using var hive = new TemporaryRegistryHive();
        foreach (var name in new[] { ChildSid, "S-1-12-1-111-222-333-444", ".DEFAULT", "S-1-5-18", ChildSid + "_Classes" })
        {
            hive.Root.CreateSubKey($@"{name}\Software").Dispose();
        }
        using var machine = hive.Root.CreateSubKey("Machine");
        var requested = new List<string>();
        var profiles = new RegistryUserProfiles(hive.Root, machine, account =>
        {
            requested.Add(account);
            return null;
        });

        using var profile = profiles.Open(sid);

        Assert.Equal(opened, profile is not null);
        Assert.Equal(opened ? new[] { sid } : [], requested);
    }

    [Fact]
    public void StateFile_KeepsTheChangesUntilNothingIsLeftToUndo()
    {
        using var directory = new TemporaryDirectory();
        var file = new BrowserPolicyStateFile(directory.Combine(BrowserPolicyStateFile.FileName));
        Assert.Empty(file.Read().Profiles);

        var state = new BrowserPolicyState();
        var child = state.GetOrAdd(" s-1-5-21-100-200-300-1002 ");
        child.Values.Add(new BrowserPolicyChange
        {
            Key = ChromeKey,
            Name = DnsMode,
            Value = RegistryData.From("off")!,
            Previous = RegistryData.From("automatic")
        });
        child.Values.Add(new BrowserPolicyChange { Key = FirefoxKey, Name = "Enabled", Value = RegistryData.From(0)! });
        file.Write(state);

        var read = file.Read();
        var entry = Assert.Single(read.Profiles);
        Assert.Equal(ChildSid, entry.Key);
        Assert.Same(entry.Value, read.Find(ChildSid.ToLowerInvariant()));
        Assert.Equal("automatic", entry.Value.Values[0].Previous!.ToValue());
        Assert.Null(entry.Value.Values[1].Previous);
        Assert.True(entry.Value.Values[1].Value.Matches(0));
        Assert.False(entry.Value.Values[1].Value.Matches("0"));
        Assert.Null(RegistryData.From(new byte[] { 1 }));

        file.Write(new BrowserPolicyState());
        Assert.False(File.Exists(file.Path));

        File.WriteAllText(file.Path, "{ damaged");
        Assert.Empty(file.Read().Profiles);
    }

    [Fact]
    public void Manager_LocksTheBrowsersOfTheFilteredAccountsOnly()
    {
        using var directory = new TemporaryDirectory();
        var profiles = new FakeProfiles("Chrome", "Edge");
        var parent = profiles.SignIn(ParentSid, "Firefox");
        var child = profiles.SignIn(ChildSid, "Opera", "Chrome");

        // The sister's session is listed before Windows loads her profile: she is checked next time.
        var status = CreateManager(directory, profiles)
            .Refresh(ExemptParent(), [ParentSid, ChildSid.ToLowerInvariant(), null, ChildSid, SisterSid]);

        Assert.All(BrowserPolicies.All, policy => Assert.Equal(policy.Value, child.GetValue(policy.KeyPath, policy.Name)));
        Assert.Equal(FakeProfile.ProtectionSecurity, child.SecurityOf(ChromeKey));
        Assert.True(parent.IsUntouched);
        Assert.Equal([ChildSid], status.Users);
        Assert.Empty(status.Failed);
        // The browsers installed only for an exempt account are not the children's concern.
        Assert.Equal(["Chrome", "Edge", "Opera"], status.Browsers);
        Assert.Equal(["Opera"], status.Unmanaged);
        Assert.True(File.Exists(directory.Combine(BrowserPolicyStateFile.FileName)));
    }

    [Fact]
    public void Manager_TakesOverExistingKeysAndUndoesOnlyItsOwnChanges()
    {
        using var directory = new TemporaryDirectory();
        var profiles = new FakeProfiles();
        var child = profiles.SignIn(ChildSid);
        // A key the account created beforehand, which it could change at will.
        child.Plant(ChromeKey, DnsMode, "automatic");
        var manager = CreateManager(directory, profiles);
        var filtered = new UserFilterOptions();

        manager.Refresh(filtered, [ChildSid]);
        Assert.Equal("off", child.GetValue(ChromeKey, DnsMode));
        Assert.Equal(FakeProfile.ProtectionSecurity, child.SecurityOf(ChromeKey));
        Assert.Equal(FakeProfile.AccountSecurity, child.SecurityOf(@"Software\Policies\Google"));

        // An administrator deletes a policy and changes another: the next check puts them back.
        child.DeleteValue(FirefoxKey, "Enabled");
        child.Plant(EdgeKey, DnsMode, "secure");
        manager.Refresh(filtered, [ChildSid]);
        Assert.Equal(0, child.GetValue(FirefoxKey, "Enabled"));
        Assert.Equal("off", child.GetValue(EdgeKey, DnsMode));

        // The administrator picks another value, then the lock is turned off.
        child.Plant(EdgeKey, DnsMode, "secure");
        var status = manager.Refresh(new UserFilterOptions { LockBrowsers = false }, [ChildSid]);

        Assert.Equal("automatic", child.GetValue(ChromeKey, DnsMode));
        Assert.Equal(FakeProfile.AccountSecurity, child.SecurityOf(ChromeKey));
        Assert.Equal("secure", child.GetValue(EdgeKey, DnsMode));
        Assert.Null(child.GetValue(FirefoxKey, "Enabled"));
        Assert.False(child.HasKey(@"Software\Policies\Mozilla"));
        Assert.False(child.HasKey(@"Software\Policies\BraveSoftware"));
        Assert.True(child.HasKey(EdgeKey));
        Assert.Empty(status.Users);
        Assert.Empty(status.Failed);
        Assert.False(File.Exists(directory.Combine(BrowserPolicyStateFile.FileName)));
    }

    [Fact]
    public void Manager_ReportsAccountsItCannotLockAndStillLocksTheOtherBrowsers()
    {
        using var directory = new TemporaryDirectory();
        var profiles = new FakeProfiles();
        var child = profiles.SignIn(ChildSid);
        // The account shut the protection out of one key; writes to another do not stay; its
        // list of browsers cannot be read.
        child.Blocked.Add(ChromeKey);
        child.Discarded.Add(EdgeKey);
        child.BrowsersFailure = new SecurityException("browsers");
        var log = new WarningLog<BrowserPolicyManager>();
        var manager = new BrowserPolicyManager(
            profiles,
            new BrowserPolicyStateFile(directory.Combine(BrowserPolicyStateFile.FileName)),
            log);
        var filtered = new UserFilterOptions();

        var failing = manager.Refresh(filtered, [ChildSid]);
        manager.Refresh(filtered, [ChildSid]);

        Assert.Equal("off", child.GetValue(@"Software\Policies\Vivaldi", DnsMode));
        Assert.Equal(1, child.GetValue(FirefoxKey, "Locked"));
        Assert.Empty(failing.Users);
        Assert.Equal([ChildSid], failing.Failed);
        Assert.Equal(2, log.Warnings.Count);
        // Once exempt, the account is no longer expected to be locked.
        Assert.Empty(manager.Refresh(new UserFilterOptions { Exempt = [new ExemptUserOptions { Sid = ChildSid }] }, []).Failed);

        child.Blocked.Clear();
        child.Discarded.Clear();
        child.BrowsersFailure = null;
        var locked = manager.Refresh(filtered, [ChildSid]);

        Assert.Equal([ChildSid], locked.Users);
        Assert.Empty(locked.Failed);
    }

    [Fact]
    public void Manager_AfterARestartUndoesTheLockOfAccountsThatBecameExempt()
    {
        using var directory = new TemporaryDirectory();
        var profiles = new FakeProfiles();
        var child = profiles.SignIn(ChildSid, "Brave");
        CreateManager(directory, profiles).Refresh(new UserFilterOptions(), [ChildSid]);
        Assert.False(child.IsUntouched);

        // Signed out, the account still counts as locked: its profile keeps the policies.
        Assert.Equal([ChildSid], CreateManager(directory, profiles).Refresh(new UserFilterOptions(), []).Users);

        var status = CreateManager(directory, profiles).Refresh(
            new UserFilterOptions { Exempt = [new ExemptUserOptions { Sid = ChildSid }] },
            [ChildSid]);

        Assert.True(child.IsUntouched);
        Assert.Empty(status.Users);
        Assert.Empty(status.Browsers);
    }

    [Fact]
    public void Manager_RetriesWhatFailsAndReportsEachProblemOnce()
    {
        using var directory = new TemporaryDirectory();
        var statePath = directory.Combine(BrowserPolicyStateFile.FileName);
        // The record of the changes cannot be written while a folder takes its place.
        Directory.CreateDirectory(statePath);
        var profiles = new FakeProfiles { MachineFailure = new UnauthorizedAccessException() };
        profiles.SignIn(ChildSid);
        var sister = profiles.SignIn(SisterSid);
        sister.Failure = new UnauthorizedAccessException("denied");
        var log = new WarningLog<BrowserPolicyManager>();
        var manager = new BrowserPolicyManager(profiles, new BrowserPolicyStateFile(statePath), log);
        var filtered = new UserFilterOptions();

        var first = manager.Refresh(filtered, [ChildSid, SisterSid]);
        manager.Refresh(filtered, [ChildSid, SisterSid]);
        Assert.Equal([ChildSid], first.Users);
        Assert.Equal([SisterSid], first.Failed);
        Assert.Empty(first.Browsers);
        Assert.Equal(2, log.Warnings.Count);

        Directory.Delete(statePath);
        sister.Failure = null;
        var recovered = manager.Refresh(filtered, [ChildSid, SisterSid]);

        Assert.Equal([ChildSid, SisterSid], recovered.Users);
        Assert.Empty(recovered.Failed);
        Assert.Equal(2, new BrowserPolicyStateFile(statePath).Read().Profiles.Count);
    }

    [Fact]
    public void Manager_RemoveAll_UndoesEveryProfileAndKeepsTheOnesThatFail()
    {
        using var directory = new TemporaryDirectory();
        var profiles = new FakeProfiles();
        var child = profiles.SignIn(ChildSid);
        child.Plant(ChromeKey, DnsMode, "automatic");
        var sister = profiles.SignIn(SisterSid);
        profiles.SignIn(FormerSid);
        CreateManager(directory, profiles).Refresh(new UserFilterOptions(), [ChildSid, SisterSid, FormerSid]);
        sister.Failure = new IOException("in use");

        // The uninstall opens the profiles itself; the account removed since has none left.
        var cleanup = CreateManager(directory, profiles)
            .RemoveAll(sid => sid == FormerSid ? null : profiles.Open(sid));

        Assert.Equal(1, cleanup.Cleaned);
        Assert.Equal([SisterSid], cleanup.Failed);
        Assert.Equal("automatic", child.GetValue(ChromeKey, DnsMode));
        Assert.Equal(FakeProfile.AccountSecurity, child.SecurityOf(ChromeKey));
        Assert.False(child.HasKey(FirefoxKey));
        Assert.False(sister.IsUntouched);
        Assert.Equal(
            [SisterSid],
            new BrowserPolicyStateFile(directory.Combine(BrowserPolicyStateFile.FileName)).Read().Profiles.Keys);
    }

    [Fact]
    public async Task Monitor_PublishesTheLockNextToTheProtectionStatus()
    {
        using var directory = new TemporaryDirectory();
        var profiles = new FakeProfiles();
        var child = profiles.SignIn(ChildSid);
        var statusFile = new ServiceStatusFile(directory.Combine("status.json"));
        statusFile.Update(status => status with { BlockedDomains = 42 });
        var settings = TestOptionsMonitor.Create(new ProtectionOptions());
        var monitor = new BrowserPolicyMonitor(
            NullLogger<BrowserPolicyMonitor>.Instance,
            settings,
            new FakeSessions(new UserSession("2", ChildSid, "Marco", IsActive: true, IsConsole: true)),
            CreateManager(directory, profiles),
            statusFile)
        {
            Interval = TimeSpan.FromMilliseconds(20)
        };

        await monitor.StartAsync(CancellationToken.None);
        try
        {
            Assert.True(await WaitUntilAsync(() => statusFile.Read()?.BrowserPolicies?.Users.Count == 1));
            settings.Set(new ProtectionOptions { Users = new UserFilterOptions { LockBrowsers = false } });
            Assert.True(await WaitUntilAsync(() => statusFile.Read()?.BrowserPolicies?.Users.Count == 0));
        }
        finally
        {
            await monitor.StopAsync(CancellationToken.None);
        }

        Assert.Equal(42, statusFile.Read()!.BlockedDomains);
        Assert.True(child.IsUntouched);
    }

    [Fact]
    public async Task Monitor_WaitsForWhatItCannotReadOrWrite()
    {
        using var directory = new TemporaryDirectory();
        var statePath = directory.Combine(BrowserPolicyStateFile.FileName);
        File.WriteAllText(statePath, "{}");
        var statusPath = directory.Combine("status.json");
        var profiles = new FakeProfiles();
        var child = profiles.SignIn(ChildSid);
        var sessions = new FakeSessions(new UserSession("2", ChildSid, "Marco", IsActive: true, IsConsole: true));
        var log = new WarningLog<BrowserPolicyMonitor>();
        var monitor = new BrowserPolicyMonitor(
            log,
            TestOptionsMonitor.Create(new ProtectionOptions()),
            sessions,
            new BrowserPolicyManager(profiles, new BrowserPolicyStateFile(statePath), NullLogger<BrowserPolicyManager>.Instance),
            new ServiceStatusFile(statusPath));

        // While the record of the changes is locked nothing is changed or published.
        using (File.Open(statePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await monitor.RefreshAsync();
            await monitor.RefreshAsync();
        }
        Assert.False(File.Exists(statusPath));
        Assert.True(child.IsUntouched);
        Assert.Single(log.Warnings);

        // Without the list of sessions nobody is signed in; the status waits for its file.
        sessions.Failure = new Win32Exception(5);
        Directory.CreateDirectory(statusPath);
        await monitor.RefreshAsync();
        await monitor.RefreshAsync();
        Directory.Delete(statusPath);
        await monitor.RefreshAsync();
        Assert.Empty(new ServiceStatusFile(statusPath).Read()!.BrowserPolicies!.Users);
        Assert.True(child.IsUntouched);

        sessions.Failure = null;
        await monitor.RefreshAsync();
        Assert.Equal([ChildSid], new ServiceStatusFile(statusPath).Read()!.BrowserPolicies!.Users);
        // One warning for the record, one for the status file, one for each reading of the sessions.
        Assert.Equal(5, log.Warnings.Count);
    }

    private static BrowserPolicyManager CreateManager(TemporaryDirectory directory, FakeProfiles profiles)
    {
        return new BrowserPolicyManager(
            profiles,
            new BrowserPolicyStateFile(directory.Combine(BrowserPolicyStateFile.FileName)),
            NullLogger<BrowserPolicyManager>.Instance);
    }

    private static UserFilterOptions ExemptParent()
    {
        return new UserFilterOptions { Exempt = [new ExemptUserOptions { Sid = ParentSid, Name = "Mamma" }] };
    }

    private static void RegisterBrowser(RegistryKey root, string keyName, string displayName)
    {
        using var browser = root.CreateSubKey($@"Software\Clients\StartMenuInternet\{keyName}");
        browser.SetValue(null, displayName);
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                return false;
            }
            await Task.Delay(20);
        }
        return true;
    }

    // The signed-in accounts, each with a profile kept in memory.
    private sealed class FakeProfiles(params string[] machineBrowsers) : IUserProfiles
    {
        private readonly Dictionary<string, FakeProfile> _signedIn = new(StringComparer.OrdinalIgnoreCase);

        public Exception? MachineFailure { get; init; }

        public FakeProfile SignIn(string sid, params string[] browsers)
        {
            var profile = new FakeProfile(browsers);
            _signedIn[sid] = profile;
            return profile;
        }

        public IUserProfileRegistry? Open(string sid)
        {
            return _signedIn.GetValueOrDefault(sid);
        }

        public IReadOnlyList<string> MachineBrowsers()
        {
            return MachineFailure is { } failure ? throw failure : machineBrowsers;
        }
    }

    // A profile as Windows creates it, with Software\Policies and nothing below it. Keys planted
    // by a test belong to the account; the keys the manager creates get the security of the
    // protection, as in the registry.
    private sealed class FakeProfile(IReadOnlyList<string> browsers) : IUserProfileRegistry
    {
        public const string AccountSecurity = "account";
        public const string ProtectionSecurity = "protection";
        private static readonly string[] InitialKeys = ["Software", @"Software\Policies"];
        private readonly Dictionary<string, Dictionary<string, object>> _keys =
            InitialKeys.ToDictionary(key => key, _ => new Dictionary<string, object>(), StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _security =
            InitialKeys.ToDictionary(key => key, _ => AccountSecurity, StringComparer.OrdinalIgnoreCase);

        // Makes every reading and change fail.
        public Exception? Failure { get; set; }

        public Exception? BrowsersFailure { get; set; }

        // Keys whose permissions shut the protection out.
        public HashSet<string> Blocked { get; } = new(StringComparer.OrdinalIgnoreCase);

        // Keys where a written value does not stay.
        public HashSet<string> Discarded { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool IsUntouched => _keys.Count == InitialKeys.Length && _keys.Values.All(values => values.Count == 0);

        public bool HasKey(string keyPath)
        {
            return _keys.ContainsKey(keyPath);
        }

        public string? SecurityOf(string keyPath)
        {
            return _security.GetValueOrDefault(keyPath);
        }

        // A value written by the account or by an administrator, not by the protection.
        public void Plant(string keyPath, string name, object value)
        {
            foreach (var path in Prefixes(keyPath).Where(prefix => _keys.TryAdd(prefix, [])))
            {
                _security[path] = AccountSecurity;
            }
            _keys[keyPath][name] = value;
        }

        public object? GetValue(string keyPath, string name)
        {
            ThrowIfFailing(keyPath);
            return _keys.GetValueOrDefault(keyPath)?.GetValueOrDefault(name);
        }

        public IReadOnlyList<string> SetValue(string keyPath, string name, object value)
        {
            ThrowIfFailing(keyPath);
            var created = Prefixes(keyPath).Where(prefix => _keys.TryAdd(prefix, [])).ToList();
            foreach (var path in created)
            {
                _security[path] = ProtectionSecurity;
            }
            if (!Discarded.Contains(keyPath))
            {
                _keys[keyPath][name] = value;
            }
            return created;
        }

        public void DeleteValue(string keyPath, string name)
        {
            ThrowIfFailing(keyPath);
            _keys.GetValueOrDefault(keyPath)?.Remove(name);
        }

        public void DeleteKeyIfEmpty(string keyPath)
        {
            if (_keys.TryGetValue(keyPath, out var values) &&
                values.Count == 0 &&
                !_keys.Keys.Any(key => key.StartsWith(keyPath + "\\", StringComparison.OrdinalIgnoreCase)))
            {
                _keys.Remove(keyPath);
                _security.Remove(keyPath);
            }
        }

        public string? Protect(string keyPath)
        {
            ThrowIfFailing(keyPath);
            if (!_security.TryGetValue(keyPath, out var current) || current == ProtectionSecurity)
            {
                return null;
            }
            _security[keyPath] = ProtectionSecurity;
            return current;
        }

        public void RestoreSecurity(string keyPath, string security)
        {
            ThrowIfFailing(keyPath);
            if (_security.ContainsKey(keyPath))
            {
                _security[keyPath] = security;
            }
        }

        public IReadOnlyList<string> RegisteredBrowsers()
        {
            return BrowsersFailure is { } failure ? throw failure : browsers;
        }

        public void Dispose()
        {
            // Kept for the next check, as Windows keeps the profile of a signed-in account.
        }

        private void ThrowIfFailing(string keyPath)
        {
            if (Failure is { } failure)
            {
                throw failure;
            }
            if (Blocked.Contains(keyPath))
            {
                throw new UnauthorizedAccessException($"Access to {keyPath} is denied.");
            }
        }

        private static IEnumerable<string> Prefixes(string keyPath)
        {
            var path = "";
            foreach (var segment in keyPath.Split('\\'))
            {
                path = path.Length == 0 ? segment : path + "\\" + segment;
                yield return path;
            }
        }
    }

    // Keeps the warnings, to check that a lasting problem is reported once.
    private sealed class WarningLog<T> : ILogger<T>
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }
}
