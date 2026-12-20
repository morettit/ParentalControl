using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace ParentalControl.Windows;

// The registry of one user profile, as the protection reads and changes it.
public interface IUserProfileRegistry : IDisposable
{
    object? GetValue(string keyPath, string name);

    // Writes the value, creating the missing keys; returns the keys it created, outermost first.
    IReadOnlyList<string> SetValue(string keyPath, string name, object value);

    void DeleteValue(string keyPath, string name);

    // Deletes the key when it holds neither values nor subkeys.
    void DeleteKeyIfEmpty(string keyPath);

    // Gives an existing key the owner and permissions of the keys the protection creates.
    // Returns the security it replaced, in SDDL or empty when it could not be read, or null when
    // the key is missing or already had that security.
    string? Protect(string keyPath);

    // Puts back the security that Protect replaced.
    void RestoreSecurity(string keyPath, string security);

    // Browsers installed for this account only.
    IReadOnlyList<string> RegisteredBrowsers();
}

public interface IUserProfiles
{
    // The registry of a signed-in account, or null when its profile is not loaded.
    IUserProfileRegistry? Open(string sid);

    // Browsers installed for every account of the computer.
    IReadOnlyList<string> MachineBrowsers();
}

// The profiles of the signed-in accounts, loaded by Windows under HKEY_USERS with their SID as
// name. Tests pass temporary keys instead of HKEY_USERS and HKEY_LOCAL_MACHINE.
[SupportedOSPlatform("windows")]
public sealed partial class RegistryUserProfiles(
    RegistryKey usersRoot,
    RegistryKey machineRoot,
    Func<string, RegistrySecurity?> newKeySecurity,
    bool privileged = false) : IUserProfiles
{
    // With the backup, restore and take-ownership privileges, which SYSTEM holds, an account
    // cannot shut the protection out of its profile by changing the permissions of its keys.
    public static RegistryUserProfiles ForThisComputer()
    {
        var privileged = ProcessPrivileges.TryEnable(
            ProcessPrivileges.Backup,
            ProcessPrivileges.Restore,
            ProcessPrivileges.TakeOwnership);
        return new RegistryUserProfiles(
            Registry.Users,
            Registry.LocalMachine,
            BrowserPolicies.CreateKeySecurity,
            privileged);
    }

    public IUserProfileRegistry? Open(string sid)
    {
        // Only real account SIDs name a profile (local, Microsoft and Microsoft Entra accounts):
        // never .DEFAULT, the _Classes keys or a path.
        if (!AccountSid().IsMatch(sid) || !RegistryUserProfile.Exists(usersRoot, sid))
        {
            return null;
        }

        return new RegistryUserProfile(usersRoot, sid, sid, newKeySecurity(sid), privileged);
    }

    public IReadOnlyList<string> MachineBrowsers()
    {
        return RegistryUserProfile.ReadBrowsers(machineRoot, RegistryUserProfile.BrowsersKey);
    }

    [GeneratedRegex(@"^S-1-(5-21|12-1)(-\d+)+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex AccountSid();
}

// A profile, found under the hive key by the name of its key. Keys are always opened from the
// hive with their whole path: Windows does not check the permissions of the keys along a path,
// which the account controls. The keys the protection creates get the given security. When the
// profile was loaded only for the operation, it is unloaded when disposed.
[SupportedOSPlatform("windows")]
public sealed class RegistryUserProfile(
    RegistryKey hive,
    string profileKey,
    string accountSid,
    RegistrySecurity? newKeySecurity,
    bool privileged = false,
    Action? afterDispose = null) : IUserProfileRegistry
{
    public const string BrowsersKey = @"Software\Clients\StartMenuInternet";

    private const char KeySeparator = '\\';
    private const AccessControlSections OwnerAndAccess = AccessControlSections.Owner | AccessControlSections.Access;
    private const int AccessDenied = 5;
    private const int CreatedNewKey = 1;
    private const int BackupRestoreOption = 0x4;
    private const int AllAccess = 0xF003F;

    public object? GetValue(string keyPath, string name)
    {
        using var key = hive.OpenSubKey(Full(keyPath));
        return key?.GetValue(name);
    }

    public IReadOnlyList<string> SetValue(string keyPath, string name, object value)
    {
        var created = CreateMissingKeys(keyPath);
        using var key = hive.OpenSubKey(Full(keyPath), writable: true)
                        ?? throw new IOException($"The registry key {keyPath} was removed meanwhile.");
        key.SetValue(name, value, value is int ? RegistryValueKind.DWord : RegistryValueKind.String);
        return created;
    }

    public void DeleteValue(string keyPath, string name)
    {
        using var key = hive.OpenSubKey(Full(keyPath), writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }

    public void DeleteKeyIfEmpty(string keyPath)
    {
        using (var key = hive.OpenSubKey(Full(keyPath)))
        {
            if (key is null || key.SubKeyCount > 0 || key.ValueCount > 0)
            {
                return;
            }
        }

        // Deleting a key takes no permission on its parent key.
        hive.DeleteSubKey(Full(keyPath), throwOnMissingSubKey: false);
    }

    public string? Protect(string keyPath)
    {
        if (newKeySecurity is null)
        {
            return null;
        }

        var path = Full(keyPath);
        string previous;
        try
        {
            using var key = hive.OpenSubKey(path, RegistryKeyPermissionCheck.ReadSubTree, RegistryRights.ReadPermissions);
            if (key is null)
            {
                return null;
            }

            var current = key.GetAccessControl(OwnerAndAccess);
            if (HasSameSecurity(current, newKeySecurity))
            {
                return null;
            }
            previous = current.GetSecurityDescriptorSddlForm(OwnerAndAccess);
        }
        catch (SecurityException)
        {
            // The account refused the protection even the right to read the permissions.
            previous = "";
        }

        // The owner first, with the right the permissions grant or with the take-ownership
        // privilege; then the permissions, which the new owner may always change.
        if (newKeySecurity.GetOwner(typeof(SecurityIdentifier)) is { } owner)
        {
            using var key = OpenExisting(path, RegistryRights.TakeOwnership);
            var ownership = new RegistrySecurity();
            ownership.SetOwner(owner);
            key.SetAccessControl(ownership);
        }

        using (var key = OpenExisting(path, RegistryRights.ChangePermissions))
        {
            var access = new RegistrySecurity();
            access.SetSecurityDescriptorSddlForm(
                newKeySecurity.GetSecurityDescriptorSddlForm(AccessControlSections.Access),
                AccessControlSections.Access);
            key.SetAccessControl(access);
        }
        return previous;
    }

    public void RestoreSecurity(string keyPath, string security)
    {
        if (newKeySecurity is null)
        {
            return;
        }

        using var key = hive.OpenSubKey(
            Full(keyPath),
            RegistryKeyPermissionCheck.ReadWriteSubTree,
            RegistryRights.ChangePermissions | RegistryRights.TakeOwnership);
        if (key is null)
        {
            return;
        }

        var previous = new RegistrySecurity();
        if (security.Length > 0)
        {
            previous.SetSecurityDescriptorSddlForm(security, OwnerAndAccess);
        }
        else
        {
            // Unknown: the account owns the key again and its permissions come from the parent.
            previous.SetOwner(new SecurityIdentifier(accountSid));
            previous.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
        }
        key.SetAccessControl(previous);
    }

    public IReadOnlyList<string> RegisteredBrowsers()
    {
        return ReadBrowsers(hive, Full(BrowsersKey));
    }

    public void Dispose()
    {
        afterDispose?.Invoke();
    }

    // A key whose permissions shut the protection out exists all the same.
    public static bool Exists(RegistryKey root, string path)
    {
        try
        {
            using var key = root.OpenSubKey(path);
            return key is not null;
        }
        catch (SecurityException)
        {
            return true;
        }
    }

    // Browsers register under Software\Clients\StartMenuInternet to be offered as the default
    // browser: one key each, whose default value is the name shown to the user.
    public static IReadOnlyList<string> ReadBrowsers(RegistryKey root, string path)
    {
        using var browsers = root.OpenSubKey(path);
        if (browsers is null)
        {
            return [];
        }

        var found = new List<string>();
        foreach (var name in browsers.GetSubKeyNames())
        {
            if (BrowserPolicies.Identify(name, ReadDisplayName(browsers, name)) is { } identified &&
                !found.Contains(identified, StringComparer.OrdinalIgnoreCase))
            {
                found.Add(identified);
            }
        }
        return found;
    }

    private static string? ReadDisplayName(RegistryKey browsers, string name)
    {
        try
        {
            using var browser = browsers.OpenSubKey(name);
            return browser?.GetValue(null) as string;
        }
        catch (SecurityException)
        {
            return null;
        }
    }

    private static bool HasSameSecurity(RegistrySecurity current, RegistrySecurity expected)
    {
        return (expected.GetOwner(typeof(SecurityIdentifier)) is not { } owner ||
                owner.Equals(current.GetOwner(typeof(SecurityIdentifier)))) &&
               current.AreAccessRulesProtected == expected.AreAccessRulesProtected &&
               DescribeRules(current).SetEquals(DescribeRules(expected));
    }

    private static HashSet<string> DescribeRules(RegistrySecurity security)
    {
        return security.GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<RegistryAccessRule>()
            .Select(rule => string.Join(
                '|',
                rule.IdentityReference.Value,
                (int)rule.RegistryRights,
                rule.InheritanceFlags,
                rule.PropagationFlags,
                rule.AccessControlType,
                rule.IsInherited))
            .ToHashSet(StringComparer.Ordinal);
    }

    private RegistryKey OpenExisting(string path, RegistryRights rights)
    {
        return hive.OpenSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree, rights)
               ?? throw new IOException($"The registry key {path} was removed meanwhile.");
    }

    private string Full(string keyPath)
    {
        return profileKey + KeySeparator + keyPath;
    }

    // Only the keys missing at the end of the path are created, each one with the security of
    // the protection; the existing keys are not opened for writing.
    private List<string> CreateMissingKeys(string keyPath)
    {
        var segments = keyPath.Split(KeySeparator, StringSplitOptions.RemoveEmptyEntries);
        var existing = segments.Length;
        while (existing > 0 && !Exists(hive, Full(Join(segments, existing))))
        {
            existing--;
        }

        var created = new List<string>();
        for (var count = existing + 1; count <= segments.Length; count++)
        {
            var path = Join(segments, count);
            if (CreateKey(Full(path)))
            {
                created.Add(path);
            }
        }
        return created;
    }

    private static string Join(string[] segments, int count)
    {
        return string.Join(KeySeparator, segments, 0, count);
    }

    // A parent key whose permissions shut the protection out is passed with the backup and
    // restore privileges. Returns whether the key was created rather than found.
    private bool CreateKey(string path)
    {
        var result = Create(path, 0, out var disposition);
        if (result == AccessDenied && privileged)
        {
            result = Create(path, BackupRestoreOption, out disposition);
        }
        if (result != 0)
        {
            throw new Win32Exception(result);
        }
        return disposition == CreatedNewKey;
    }

    private int Create(string path, int options, out int disposition)
    {
        var descriptor = newKeySecurity?.GetSecurityDescriptorBinaryForm();
        var pinned = descriptor is null ? default : GCHandle.Alloc(descriptor, GCHandleType.Pinned);
        try
        {
            var attributes = new SecurityAttributes
            {
                Length = Marshal.SizeOf<SecurityAttributes>(),
                SecurityDescriptor = descriptor is null ? IntPtr.Zero : pinned.AddrOfPinnedObject()
            };
            var result = RegCreateKeyEx(
                hive.Handle,
                path,
                0,
                null,
                options,
                AllAccess,
                ref attributes,
                out var key,
                out disposition);
            key.Dispose();
            return result;
        }
        finally
        {
            if (pinned.IsAllocated)
            {
                pinned.Free();
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public IntPtr SecurityDescriptor;
        public int InheritHandle;
    }

    [DllImport("advapi32.dll", EntryPoint = "RegCreateKeyExW", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int RegCreateKeyEx(
        SafeRegistryHandle key,
        string subKey,
        int reserved,
        string? className,
        int options,
        int desired,
        ref SecurityAttributes securityAttributes,
        out SafeRegistryHandle result,
        out int disposition);
}
