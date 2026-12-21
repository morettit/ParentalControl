using System.ComponentModel;
using System.Security;
using Microsoft.Extensions.Logging;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Platform;
using ParentalControl.Windows;

namespace ParentalControl.Application;

// Keeps the browser policies of the filtered accounts in place: it sets them in the profiles of
// the signed-in filtered accounts, gives their keys permissions the accounts cannot change, puts
// back what someone removes, and undoes its own changes for the accounts that become exempt or
// when the setting is turned off. An account counts as locked only once every policy has been
// read back in place; each policy is handled on its own, so one that fails stops no other.
// The undo also opens the profiles of the accounts that are not signed in, through
// openProfileForCleanup; without it, only the signed-in accounts can be cleaned.
public sealed class BrowserPolicyManager(
    IUserProfiles profiles,
    BrowserPolicyStateFile stateFile,
    ILogger<BrowserPolicyManager> logger,
    Func<string, IUserProfileRegistry?>? openProfileForCleanup = null) : IBrowserPolicyEnforcer
{
    private static readonly string[] PolicyKeys = BrowserPolicies.All
        .Select(policy => policy.KeyPath)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    private readonly Dictionary<string, HashSet<string>> _reported = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _failed = new(StringComparer.OrdinalIgnoreCase);
    private BrowserPolicyState? _state;
    private bool _dirty;
    private bool _saveFailing;

    public BrowserPolicyStatus Refresh(UserFilterOptions users, IEnumerable<string?> signedInSids)
    {
        var state = _state ??= stateFile.Read();
        foreach (var sid in signedInSids.OfType<string>().Select(BrowserPolicyState.Normalize).Distinct())
        {
            Check(state, sid, filtered: !users.IsExempt(sid), users.LockBrowsers);
        }
        Save(state);
        return Describe(state, users);
    }

    public BrowserPolicyCleanup RemoveAll()
    {
        return RemoveAll(openProfileForCleanup ?? profiles.Open);
    }

    // The registry of Windows answers at once.
    Task<BrowserPolicyStatus> IBrowserPolicyEnforcer.RefreshAsync(
        UserFilterOptions users,
        IEnumerable<string?> signedInSids,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(Refresh(users, signedInSids));
    }

    Task<BrowserPolicyCleanup> IBrowserPolicyEnforcer.RemoveAllAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(RemoveAll());
    }

    // Undoes every change, for example when the protection is removed: the caller opens the
    // profiles, including those of the accounts that are not signed in.
    public BrowserPolicyCleanup RemoveAll(Func<string, IUserProfileRegistry?> openProfile)
    {
        var state = _state ??= stateFile.Read();
        var cleaned = 0;
        var failed = new List<string>();
        foreach (var (sid, entry) in state.Profiles.ToArray())
        {
            var hadChanges = entry.HasChanges;
            var outcome = new Outcome();
            Attempt(sid, outcome, () =>
            {
                // A profile that no longer exists has nothing left to undo.
                using var profile = openProfile(sid);
                if (profile is not null)
                {
                    Remove(profile, state, sid);
                    outcome.Opened = true;
                }
                state.Profiles.Remove(sid);
                _dirty = true;
            });
            if (outcome.Failed)
            {
                failed.Add(sid);
            }
            else if (outcome.Opened && hadChanges)
            {
                cleaned++;
            }
        }
        Save(state);
        return new BrowserPolicyCleanup(cleaned, failed);
    }

    private void Check(BrowserPolicyState state, string sid, bool filtered, bool lockBrowsers)
    {
        var outcome = new Outcome();
        Attempt(sid, outcome, () =>
        {
            using var profile = profiles.Open(sid);
            if (profile is null)
            {
                return;
            }

            outcome.Opened = true;
            // Browsers installed in the profile of an exempt account cannot be used by others.
            Attempt(sid, outcome, () => RecordBrowsers(state, sid, filtered ? profile.RegisteredBrowsers() : []));
            if (filtered && lockBrowsers)
            {
                outcome.Locked = Apply(profile, state, sid, outcome);
            }
            else
            {
                Attempt(sid, outcome, () => Remove(profile, state, sid));
            }
        });

        // A profile not loaded yet says nothing new; one that cannot be opened is a failure.
        if (outcome.Opened || outcome.Failed)
        {
            if (filtered && lockBrowsers && !outcome.Locked)
            {
                _failed.Add(sid);
            }
            else
            {
                _failed.Remove(sid);
            }
        }
        if (!outcome.Failed)
        {
            _reported.Remove(sid);
        }
    }

    private bool Apply(IUserProfileRegistry profile, BrowserPolicyState state, string sid, Outcome outcome)
    {
        var entry = state.GetOrAdd(sid);
        var steps = new Outcome();
        foreach (var keyPath in PolicyKeys)
        {
            Attempt(sid, steps, () => Protect(profile, entry, keyPath));
        }

        var written = 0;
        foreach (var policy in BrowserPolicies.All)
        {
            Attempt(sid, steps, () =>
            {
                if (Write(profile, entry, policy))
                {
                    written++;
                }
            });
        }
        if (written > 0)
        {
            logger.LogInformation("Set {Count} browser policies for account {Sid}.", written, sid);
        }

        var inPlace = false;
        Attempt(sid, steps, () => inPlace = BrowserPolicies.All.All(policy =>
            Equals(profile.GetValue(policy.KeyPath, policy.Name), policy.Value)));
        if (steps.Failed)
        {
            outcome.Failed = true;
        }

        var locked = inPlace && !steps.Failed;
        SetLocked(entry, locked);
        return locked;
    }

    // A key that existed before, perhaps created by the account itself, would otherwise stay in
    // the account's hands: it gets the security of the protection, and the security it had is
    // kept for the undo.
    private void Protect(IUserProfileRegistry profile, BrowserPolicyProfile entry, string keyPath)
    {
        if (profile.Protect(keyPath) is not { } previous ||
            entry.CreatedKeys.Contains(keyPath, StringComparer.OrdinalIgnoreCase) ||
            entry.ProtectedKeys.Any(key => key.Key.Equals(keyPath, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        entry.ProtectedKeys.Add(new BrowserPolicyKeySecurity { Key = keyPath, Previous = previous });
        _dirty = true;
    }

    private bool Write(IUserProfileRegistry profile, BrowserPolicyProfile entry, BrowserPolicy policy)
    {
        var current = profile.GetValue(policy.KeyPath, policy.Name);
        if (Equals(current, policy.Value))
        {
            return false;
        }

        var created = profile.SetValue(policy.KeyPath, policy.Name, policy.Value);
        // Recorded once written: the first time the value is taken over, with the one it
        // replaced, for the undo; later it is only put back, for example after a deletion.
        if (!entry.Values.Any(change => IsFor(change, policy)))
        {
            entry.Values.Add(new BrowserPolicyChange
            {
                Key = policy.KeyPath,
                Name = policy.Name,
                Value = RegistryData.From(policy.Value)!,
                Previous = RegistryData.From(current)
            });
        }
        entry.CreatedKeys = [.. entry.CreatedKeys.Union(created, StringComparer.OrdinalIgnoreCase)];
        _dirty = true;
        return true;
    }

    private void Remove(IUserProfileRegistry profile, BrowserPolicyState state, string sid)
    {
        var entry = state.Find(sid);
        if (entry is null)
        {
            return;
        }
        if (!entry.HasChanges)
        {
            SetLocked(entry, false);
            return;
        }

        // A value someone else changed since then is theirs now.
        var ours = entry.Values.Where(change => change.Value.Matches(profile.GetValue(change.Key, change.Name)));
        foreach (var change in ours)
        {
            if (change.Previous?.ToValue() is { } previous)
            {
                profile.SetValue(change.Key, change.Name, previous);
            }
            else
            {
                profile.DeleteValue(change.Key, change.Name);
            }
        }

        foreach (var key in entry.CreatedKeys.OrderByDescending(key => key.Count(character => character == '\\')))
        {
            profile.DeleteKeyIfEmpty(key);
        }
        foreach (var key in entry.ProtectedKeys)
        {
            profile.RestoreSecurity(key.Key, key.Previous);
        }

        entry.Values.Clear();
        entry.CreatedKeys.Clear();
        entry.ProtectedKeys.Clear();
        SetLocked(entry, false);
        _dirty = true;
        logger.LogInformation("Removed the browser policies of account {Sid}.", sid);
    }

    private void SetLocked(BrowserPolicyProfile entry, bool locked)
    {
        if (entry.Locked != locked)
        {
            entry.Locked = locked;
            _dirty = true;
        }
    }

    private void RecordBrowsers(BrowserPolicyState state, string sid, IReadOnlyList<string> browsers)
    {
        var entry = state.Find(sid);
        if ((entry is null && browsers.Count == 0) ||
            (entry is not null && entry.Browsers.SequenceEqual(browsers, StringComparer.OrdinalIgnoreCase)))
        {
            return;
        }

        state.GetOrAdd(sid).Browsers = [.. browsers];
        _dirty = true;
    }

    private BrowserPolicyStatus Describe(BrowserPolicyState state, UserFilterOptions users)
    {
        IReadOnlyList<string> machine;
        try
        {
            machine = profiles.MachineBrowsers();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException)
        {
            machine = [];
        }

        var browsers = machine
            .Concat(state.Profiles.Values.SelectMany(profile => profile.Browsers))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return new BrowserPolicyStatus
        {
            Users = state.Profiles
                .Where(profile => profile.Value.Locked)
                .Select(profile => profile.Key)
                .Order(StringComparer.Ordinal)
                .ToArray(),
            // Failures of accounts that the settings no longer lock are past.
            Failed = _failed
                .Where(sid => users.LockBrowsers && !users.IsExempt(sid))
                .Order(StringComparer.Ordinal)
                .ToArray(),
            Browsers = browsers,
            Unmanaged = browsers.Where(browser => !BrowserPolicies.IsManaged(browser)).ToArray()
        };
    }

    // A step that fails is retried at the next check; each problem of an account is logged once,
    // not at every check.
    private void Attempt(string sid, Outcome outcome, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (
            ex is UnauthorizedAccessException or IOException or SecurityException or Win32Exception
                or InvalidOperationException or ArgumentException)
        {
            outcome.Failed = true;
            if (!_reported.TryGetValue(sid, out var messages))
            {
                messages = new HashSet<string>(StringComparer.Ordinal);
                _reported[sid] = messages;
            }
            if (messages.Add(ex.Message))
            {
                logger.LogWarning(ex, "Could not update the browser policies of account {Sid}.", sid);
            }
        }
    }

    private void Save(BrowserPolicyState state)
    {
        if (!_dirty)
        {
            return;
        }

        foreach (var sid in state.Profiles.Where(profile => profile.Value.IsEmpty).Select(profile => profile.Key).ToArray())
        {
            state.Profiles.Remove(sid);
        }

        try
        {
            stateFile.Write(state);
            _dirty = false;
            _saveFailing = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Kept in memory and written at the next check.
            if (!_saveFailing)
            {
                _saveFailing = true;
                logger.LogWarning(ex, "Could not save what the browser policies changed.");
            }
        }
    }

    private static bool IsFor(BrowserPolicyChange change, BrowserPolicy policy)
    {
        return change.Key.Equals(policy.KeyPath, StringComparison.OrdinalIgnoreCase) &&
               change.Name.Equals(policy.Name, StringComparison.OrdinalIgnoreCase);
    }

    // What one check of an account found.
    private sealed class Outcome
    {
        public bool Opened { get; set; }

        public bool Locked { get; set; }

        public bool Failed { get; set; }
    }
}

