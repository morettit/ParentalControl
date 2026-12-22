using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ParentalControl.Windows;

// Privileges of the process. SYSTEM and elevated administrators hold the backup, restore and
// take-ownership privileges, but each process has to turn them on before using them.
[SupportedOSPlatform("windows")]
public static class ProcessPrivileges
{
    public const string Backup = "SeBackupPrivilege";
    public const string Restore = "SeRestorePrivilege";
    public const string TakeOwnership = "SeTakeOwnershipPrivilege";

    private const uint AdjustPrivileges = 0x0020;
    private const uint QueryToken = 0x0008;
    private const int PrivilegeEnabled = 0x0002;
    private const int NotAllAssigned = 1300;

    // Turns the privileges on; false when the account of the process lacks any of them.
    public static bool TryEnable(params string[] names)
    {
        using var current = Process.GetCurrentProcess();
        if (!OpenProcessToken(current.Handle, AdjustPrivileges | QueryToken, out var token))
        {
            return false;
        }

        try
        {
            var enabled = true;
            foreach (var name in names)
            {
                var privileges = new TokenPrivileges { PrivilegeCount = 1, Attributes = PrivilegeEnabled };
                var adjusted = LookupPrivilegeValue(null, name, out privileges.Luid) &&
                               AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero) &&
                               Marshal.GetLastWin32Error() != NotAllAssigned;
                enabled = enabled && adjusted;
            }
            return enabled;
        }
        finally
        {
            CloseHandle(token);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TokenPrivileges
    {
        public int PrivilegeCount;
        public long Luid;
        public int Attributes;
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", EntryPoint = "LookupPrivilegeValueW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValue(string? system, string name, out long luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AdjustTokenPrivileges(
        IntPtr token,
        [MarshalAs(UnmanagedType.Bool)] bool disableAll,
        ref TokenPrivileges newState,
        int bufferLength,
        IntPtr previousState,
        IntPtr returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
