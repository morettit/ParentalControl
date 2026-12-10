using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Extensions.Logging.Abstractions;
using ParentalControl.Application;
using ParentalControl.Blocklists;
using ParentalControl.Configuration;
using ParentalControl.Tracking;
using ParentalControl.Windows;

namespace ParentalControl.Tests;

public sealed class UserFilterTests
{
    private const string ParentSid = "S-1-5-21-100-200-300-1001";
    private const string ChildSid = "S-1-5-21-100-200-300-1002";

    private static readonly UserSession Parent = new(1, ParentSid, "Mamma", IsActive: true, IsConsole: true);
    private static readonly UserSession Child = new(2, ChildSid, "Marco", IsActive: true, IsConsole: false);

    [Fact]
    public void Policy_FiltersEveryAccountWithoutExemptUsers()
    {
        var scope = UserFilterPolicy.Decide(new UserFilterOptions { Everyone = ["malware"] }, [Parent]);

        Assert.True(scope.IsComplete);
        Assert.Equal(ParentSid, scope.UserSid);
        Assert.Equal("Mamma", scope.UserName);
    }

    [Fact]
    public void Policy_ActiveSession_LiftsTheBlocksWhileAnExemptUserIsAtTheComputer()
    {
        var options = ExemptParent(UserFilterMode.ActiveSession);

        // Marco is still signed in, but Mamma switched user and is at the computer.
        var parentAtTheComputer = UserFilterPolicy.Decide(options, [Parent, Child with { IsActive = false }]);
        var childAtTheComputer = UserFilterPolicy.Decide(
            options,
            [Parent with { IsActive = false, IsConsole = false }, Child with { IsConsole = true }]);

        Assert.False(parentAtTheComputer.IsComplete);
        Assert.True(parentAtTheComputer.Includes("malware"));
        Assert.False(parentAtTheComputer.Includes("adult"));
        Assert.Equal(ParentSid, parentAtTheComputer.UserSid);
        Assert.True(childAtTheComputer.IsComplete);
        Assert.Equal(ChildSid, childAtTheComputer.UserSid);
        Assert.Equal("Marco", childAtTheComputer.UserName);
    }

    [Fact]
    public void Policy_AnySession_KeepsTheBlocksWhileAFilteredUserIsSignedIn()
    {
        var options = ExemptParent(UserFilterMode.AnySession);

        var withChild = UserFilterPolicy.Decide(options, [Parent, Child with { IsActive = false }]);
        var parentAlone = UserFilterPolicy.Decide(options, [Parent]);

        Assert.True(withChild.IsComplete);
        Assert.Equal(ParentSid, withChild.UserSid);
        Assert.False(parentAlone.IsComplete);
    }

    [Fact]
    public void Policy_BlocksEverythingWhenNobodyIsRecognisedAsExempt()
    {
        var options = ExemptParent(UserFilterMode.ActiveSession);

        var nobody = UserFilterPolicy.Decide(options, []);
        var disconnected = UserFilterPolicy.Decide(options, [Parent with { IsActive = false }]);
        var unknown = UserFilterPolicy.Decide(options, [Parent with { UserSid = null }]);
        // A remote session of an exempt user does not lift the blocks of the child at the console.
        var remote = UserFilterPolicy.Decide(
            options,
            [Parent with { IsConsole = false }, Child with { IsConsole = true }]);

        Assert.True(nobody.IsComplete);
        Assert.Equal("", nobody.UserSid);
        Assert.True(disconnected.IsComplete);
        Assert.Equal("", disconnected.UserName);
        Assert.True(unknown.IsComplete);
        Assert.Equal("Mamma", unknown.UserName);
        Assert.True(remote.IsComplete);
        Assert.Equal(ChildSid, remote.UserSid);
    }

    [Fact]
    public void Scope_ComparesTheBlocksAndTheUserSeparately()
    {
        var everyone = new FilterScope(false, [" Malware ", "", "configured"], ParentSid, "Mamma");

        Assert.True(everyone.Includes("malware"));
        Assert.True(everyone.Includes("CONFIGURED"));
        Assert.False(everyone.Includes("adult"));
        Assert.Equal(2, everyone.EveryoneCategories.Count);
        Assert.True(FilterScope.Complete.Includes("adult"));
        Assert.True(everyone.HasSameRules(new FilterScope(false, ["configured", "MALWARE"])));
        Assert.False(everyone.HasSameRules(new FilterScope(false, ["malware"])));
        Assert.False(everyone.HasSameRules(FilterScope.Complete));
        Assert.True(FilterScope.Complete.HasSameRules(new FilterScope(true, ["ignored"], ChildSid)));
        Assert.True(everyone.HasSameUser(new FilterScope(true, [], ParentSid.ToLowerInvariant(), "Mamma")));
        Assert.False(everyone.HasSameUser(new FilterScope(false, [], ParentSid, "Papà")));
    }

    [Fact]
    public void Map_KeepsEveryCategoryOfADomainAndSharesTheirCombinations()
    {
        var builder = new BlockedDomainMap.Builder();
        builder.Add("casino.example", "gambling");
        builder.Add("casino.example", "adult");
        builder.Add("CASINO.example", "Gambling");
        builder.Add("poker.example", "gambling");
        builder.Add("poker.example", "adult");
        builder.Add("tracker.example", "malware");
        var map = builder.Build();

        Assert.Equal(3, map.Count);
        Assert.Equal(["gambling", "adult"], map.GetCategories("casino.example"));
        Assert.Same(map.GetCategories("casino.example"), map.GetCategories("poker.example"));
        Assert.Empty(map.GetCategories("unlisted.example"));
        Assert.Equal(
            ["casino.example", "poker.example"],
            map.DomainsIn(category => category == "adult").Order(StringComparer.Ordinal));
        Assert.Equal(["tracker.example"], map.DomainsIn(category => category == "malware"));
    }

    [Fact]
    public void Map_TellsWhetherTheBlocksChanged()
    {
        var map = BlockedDomainMap.FromCategories(new Dictionary<string, string>
        {
            ["a.example"] = "adult",
            ["b.example"] = "gambling"
        });

        Assert.True(map.HasSameBlocks(map));
        Assert.True(map.HasSameBlocks(BlockedDomainMap.FromCategories(new Dictionary<string, string>
        {
            ["B.example"] = "Gambling",
            ["a.example"] = "adult"
        })));
        Assert.False(map.HasSameBlocks(BlockedDomainMap.FromCategories(new Dictionary<string, string>
        {
            ["a.example"] = "adult",
            ["b.example"] = "adult"
        })));
        Assert.False(map.HasSameBlocks(BlockedDomainMap.FromCategories(new Dictionary<string, string>
        {
            ["a.example"] = "adult",
            ["c.example"] = "gambling"
        })));
        Assert.False(map.HasSameBlocks(BlockedDomainMap.Empty));
    }

    [Fact]
    public void View_FindsOnlyTheCategoriesOfTheScope()
    {
        var builder = new BlockedDomainMap.Builder();
        builder.Add("example.com", "adult");
        builder.Add("ads.example.com", "social");
        builder.Add("ads.example.com", "malware");
        var map = builder.Build();

        var complete = map.CreateView(FilterScope.Complete.Includes);
        var malwareOnly = map.CreateView(new FilterScope(false, ["malware"]).Includes);
        var nothing = map.CreateView(new FilterScope(false, []).Includes);

        Assert.Equal("social", complete.FindCategory("cdn.ads.example.com."));
        Assert.Equal("adult", complete.FindCategory("*.www.EXAMPLE.com"));
        Assert.Equal("malware", malwareOnly.FindCategory("cdn.ads.example.com"));
        // The parent domain is listed by a category that is not blocked for everyone.
        Assert.Null(malwareOnly.FindCategory("www.example.com"));
        Assert.Null(nothing.FindCategory("ads.example.com"));
    }

    [Fact]
    public async Task Monitor_FollowsTheSignedInUsersAndClearsTheDnsCacheWhenTheBlocksChange()
    {
        var settings = TestOptionsMonitor.Create(new ProtectionOptions
        {
            Users = ExemptParent(UserFilterMode.ActiveSession)
        });
        var tracking = new TrackingWorker(NullLogger<TrackingWorker>.Instance, settings);
        var sessions = new FakeSessions(Child with { IsConsole = true });
        var flushes = 0;
        var monitor = CreateMonitor(settings, tracking, sessions, () =>
        {
            flushes++;
            return Task.CompletedTask;
        });

        // Every block already applied at start-up: only the recorded user changes.
        await monitor.RefreshAsync();
        Assert.True(tracking.Scope.IsComplete);
        Assert.Equal("Marco", tracking.Scope.UserName);
        Assert.Equal(0, flushes);

        sessions.Set(Parent, Child with { IsActive = false });
        await monitor.RefreshAsync();
        await monitor.RefreshAsync();
        Assert.False(tracking.Scope.IsComplete);
        Assert.Equal(ParentSid, tracking.Scope.UserSid);
        Assert.Equal(1, flushes);

        // Without the list of sessions nobody is recognised as exempt.
        sessions.Failure = new Win32Exception(5);
        await monitor.RefreshAsync();
        Assert.True(tracking.Scope.IsComplete);
        Assert.Equal("", tracking.Scope.UserSid);
        Assert.Equal(2, flushes);
    }

    [Fact]
    public async Task Monitor_AppliesSavedSettingsEvenWhenTheDnsCacheCannotBeCleared()
    {
        var settings = TestOptionsMonitor.Create(new ProtectionOptions());
        var tracking = new TrackingWorker(NullLogger<TrackingWorker>.Instance, settings);
        var sessions = new FakeSessions(Parent);
        var attempts = 0;
        var monitor = CreateMonitor(settings, tracking, sessions, () =>
        {
            attempts++;
            throw new InvalidOperationException("ipconfig is not available.");
        });

        settings.Set(new ProtectionOptions { Users = ExemptParent(UserFilterMode.ActiveSession) });
        await monitor.RefreshAsync();
        Assert.False(tracking.Scope.IsComplete);
        Assert.False(tracking.Scope.Includes(ProtectionOptions.ManualCategory));

        settings.Set(new ProtectionOptions
        {
            Users = new UserFilterOptions
            {
                Exempt = ExemptParent(UserFilterMode.ActiveSession).Exempt,
                Everyone = ["malware", ProtectionOptions.ManualCategory]
            }
        });
        await monitor.RefreshAsync();
        Assert.True(tracking.Scope.Includes(ProtectionOptions.ManualCategory));
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task Monitor_ChecksTheSessionsUntilTheProtectionStops()
    {
        var settings = TestOptionsMonitor.Create(new ProtectionOptions
        {
            Users = ExemptParent(UserFilterMode.ActiveSession)
        });
        var tracking = new TrackingWorker(NullLogger<TrackingWorker>.Instance, settings);
        var sessions = new FakeSessions(Child with { IsConsole = true });
        var monitor = CreateMonitor(settings, tracking, sessions, () => Task.CompletedTask);

        await monitor.StartAsync(CancellationToken.None);
        try
        {
            Assert.True(await WaitUntilAsync(() => tracking.Scope.UserName == "Marco"));
            sessions.Set(Parent);
            Assert.True(await WaitUntilAsync(() => !tracking.Scope.IsComplete));
        }
        finally
        {
            await monitor.StopAsync(CancellationToken.None);
        }

        Assert.True(monitor.ExecuteTask?.IsCompletedSuccessfully);
    }

    [Fact]
    public void Hosts_KeepOnlyTheCategoriesForEveryoneWhileSomeoneIsExempt()
    {
        var builder = new BlockedDomainMap.Builder();
        builder.Add("mine.example", ProtectionOptions.ManualCategory);
        builder.Add("casino.example", "gambling");
        builder.Add("virus.example", "gambling");
        builder.Add("virus.example", "malware");
        var blocked = builder.Build();
        var exempt = ExemptParent(UserFilterMode.ActiveSession).Exempt;

        Assert.Equal(
            ["casino.example", "mine.example", "virus.example"],
            ProtectionWorker.SelectHostsDomains(new ProtectionOptions(), blocked).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["mine.example", "virus.example"],
            ProtectionWorker.SelectHostsDomains(new ProtectionOptions
            {
                // A hand-edited settings file can leave empty entries.
                Users = new UserFilterOptions { Exempt = exempt, Everyone = [" Malware", null!, "configured"] }
            }, blocked).Order(StringComparer.Ordinal));
        Assert.Empty(ProtectionWorker.SelectHostsDomains(new ProtectionOptions
        {
            Users = new UserFilterOptions { Exempt = exempt }
        }, blocked));
    }

    [Fact]
    public void Hosts_AreRewrittenWhenTheExemptionsOrTheCategoriesForEveryoneChange()
    {
        var withoutExemptions = new ProtectionOptions { Users = new UserFilterOptions { Everyone = ["malware"] } };
        var exempt = new ProtectionOptions { Users = ExemptParent(UserFilterMode.ActiveSession) };

        // Without exempt users every block already applies to everyone.
        Assert.True(ProtectionWorker.HaveSameBlockSources(new ProtectionOptions(), withoutExemptions));
        Assert.False(ProtectionWorker.HaveSameBlockSources(withoutExemptions, exempt));
        Assert.False(ProtectionWorker.HaveSameBlockSources(exempt, new ProtectionOptions
        {
            Users = new UserFilterOptions
            {
                Exempt = exempt.Users.Exempt,
                Everyone = ["malware", ProtectionOptions.ManualCategory]
            }
        }));
        // Which account is exempt and the mode only change the DNS filter, not the hosts file.
        Assert.True(ProtectionWorker.HaveSameBlockSources(exempt, new ProtectionOptions
        {
            Users = new UserFilterOptions
            {
                Mode = UserFilterMode.AnySession,
                Exempt = [new ExemptUserOptions { Sid = ChildSid, Name = "Marco" }],
                Everyone = ["MALWARE "]
            }
        }));
    }

    [Fact]
    public async Task Apply_WritesOnlyTheBlocksForEveryoneToTheHostsFile()
    {
        using var directory = new TemporaryDirectory();
        var hostsPath = directory.Combine("hosts");
        await File.WriteAllTextAsync(hostsPath, HostsBlocker.MergeManagedHostsContent(
            "127.0.0.1 localhost\r\n",
            HostsBlocker.BuildHostEntries(["previous.example"])));
        var settings = TestOptionsMonitor.Create(new ProtectionOptions());
        var tracking = new TrackingWorker(NullLogger<TrackingWorker>.Instance, settings);
        var flushes = 0;
        var worker = CreateWorker(directory, hostsPath, settings, tracking, () =>
        {
            flushes++;
            return Task.CompletedTask;
        });
        var exempt = ExemptParent(UserFilterMode.ActiveSession).Exempt;

        var blocked = await worker.ApplyAsync(new ProtectionOptions
        {
            BlockedDomains = ["mine.example"],
            Users = new UserFilterOptions { Exempt = exempt, Everyone = ["malware"] }
        }, CancellationToken.None);

        // The DNS filter still knows every block; the hosts file has none left for everyone.
        Assert.Equal(1, blocked);
        Assert.Equal("configured", tracking.FindCategory("mine.example"));
        var cleared = await File.ReadAllTextAsync(hostsPath);
        Assert.DoesNotContain("previous.example", cleared);
        Assert.DoesNotContain("mine.example", cleared);
        Assert.Contains("localhost", cleared);

        await worker.ApplyAsync(new ProtectionOptions
        {
            BlockedDomains = ["mine.example"],
            Users = new UserFilterOptions { Exempt = exempt, Everyone = [ProtectionOptions.ManualCategory] }
        }, CancellationToken.None);

        Assert.Contains("mine.example", await File.ReadAllTextAsync(hostsPath));
        // Each change of the hosts file cleared the DNS cache once.
        Assert.Equal(2, flushes);
    }

    [Fact]
    public async Task Apply_ClearsTheDnsCacheWhenOnlyTheDnsFilterChanges()
    {
        using var directory = new TemporaryDirectory();
        var hostsPath = directory.Combine("hosts");
        await File.WriteAllTextAsync(hostsPath, "127.0.0.1 localhost\r\n");
        var settings = TestOptionsMonitor.Create(new ProtectionOptions());
        var tracking = new TrackingWorker(NullLogger<TrackingWorker>.Instance, settings);
        var flushes = 0;
        var worker = CreateWorker(directory, hostsPath, settings, tracking, () =>
        {
            flushes++;
            return flushes == 3
                ? Task.FromException(new InvalidOperationException("ipconfig is not available."))
                : Task.CompletedTask;
        });
        var exempt = ExemptParent(UserFilterMode.ActiveSession).Exempt;
        ProtectionOptions Blocking(params string[] sites) => new()
        {
            BlockedDomains = sites,
            Users = new UserFilterOptions { Exempt = exempt, Everyone = ["malware"] }
        };

        await worker.ApplyAsync(Blocking("one.example"), CancellationToken.None);
        await worker.ApplyAsync(Blocking("one.example"), CancellationToken.None);
        Assert.Equal(1, flushes);

        await worker.ApplyAsync(Blocking("one.example", "two.example"), CancellationToken.None);
        Assert.Equal(2, flushes);
        // A DNS cache that cannot be cleared does not undo the new blocks.
        Assert.Equal(1, await worker.ApplyAsync(Blocking("three.example"), CancellationToken.None));
        Assert.Equal(3, flushes);
        Assert.Equal("configured", tracking.FindCategory("three.example"));
        Assert.Equal("127.0.0.1 localhost\r\n", await File.ReadAllTextAsync(hostsPath));

        // Without exempt users a hosts file that cannot be read stops the update, but the DNS
        // filter already has the new blocks and its cache is cleared.
        File.Delete(hostsPath);
        await Assert.ThrowsAsync<FileNotFoundException>(() => worker.ApplyAsync(
            new ProtectionOptions { BlockedDomains = ["four.example"] },
            CancellationToken.None));
        Assert.Equal("configured", tracking.FindCategory("four.example"));
        Assert.Equal(4, flushes);
    }

    [Fact]
    public void WindowsSessions_ListTheSessionOfThisProcess()
    {
        var sessionId = Process.GetCurrentProcess().SessionId;

        Assert.Contains(WindowsUserSessions.EnumerateSessions(), session => session.SessionId == sessionId);
        var current = new WindowsUserSessions()
            .GetSessions()
            .SingleOrDefault(session => session.SessionId == sessionId);
        // Under a service account (session 0) the session has no user and is not listed.
        if (current is not null &&
            string.Equals(current.UserName, Environment.UserName, StringComparison.OrdinalIgnoreCase))
        {
            Assert.Equal(WindowsIdentity.GetCurrent().User?.Value, current.UserSid);
        }
    }

    private static UserFilterOptions ExemptParent(UserFilterMode mode)
    {
        return new UserFilterOptions
        {
            Mode = mode,
            Exempt = [new ExemptUserOptions { Sid = ParentSid, Name = "Mamma" }],
            Everyone = ["malware"]
        };
    }

    private static ProtectionWorker CreateWorker(
        TemporaryDirectory directory,
        string hostsPath,
        TestOptionsMonitor<ProtectionOptions> settings,
        TrackingWorker tracking,
        Func<Task> flushDnsCache)
    {
        return new ProtectionWorker(
            NullLogger<ProtectionWorker>.Instance,
            settings,
            new HostsBlocker(NullLogger<HostsBlocker>.Instance)
            {
                HostsPath = hostsPath,
                FlushDnsCache = flushDnsCache
            },
            new BlocklistComposer(
                new CategoryListDownloader(NullLogger<CategoryListDownloader>.Instance, directory.Path),
                NullLogger<BlocklistComposer>.Instance),
            tracking);
    }

    private static UserFilterMonitor CreateMonitor(
        TestOptionsMonitor<ProtectionOptions> settings,
        TrackingWorker tracking,
        IUserSessionSource sessions,
        Func<Task> flushDnsCache)
    {
        return new UserFilterMonitor(
            NullLogger<UserFilterMonitor>.Instance,
            settings,
            tracking,
            sessions,
            flushDnsCache)
        {
            Interval = TimeSpan.FromMilliseconds(20)
        };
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

    private sealed class FakeSessions(params UserSession[] signedIn) : IUserSessionSource
    {
        private volatile UserSession[] _sessions = signedIn;

        public Exception? Failure { get; set; }

        public void Set(params UserSession[] sessions)
        {
            _sessions = sessions;
        }

        public IReadOnlyList<UserSession> GetSessions()
        {
            return Failure is { } failure ? throw failure : _sessions;
        }
    }
}
