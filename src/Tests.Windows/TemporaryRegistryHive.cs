using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace ParentalControl.Tests;

// A registry hive of its own, stored in a temporary file: Windows loads it outside HKEY_USERS
// and HKEY_LOCAL_MACHINE, so the tests never change the registry of the computer. Keys in such
// a hive cannot get a security of their own.
internal sealed class TemporaryRegistryHive : IDisposable
{
    private const int AllAccess = 0xF003F;
    private readonly TemporaryDirectory _directory = new();

    public TemporaryRegistryHive()
    {
        var result = RegLoadAppKey(_directory.Combine("registry.hiv"), out var handle, AllAccess, 0, 0);
        if (result != 0)
        {
            throw new Win32Exception(result);
        }
        Root = RegistryKey.FromHandle(handle);
    }

    public RegistryKey Root { get; }

    public void Dispose()
    {
        // Windows unloads the hive once its last key is closed.
        Root.Dispose();
        _directory.Dispose();
    }

    [DllImport("advapi32.dll", EntryPoint = "RegLoadAppKeyW", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int RegLoadAppKey(
        string file,
        out SafeRegistryHandle key,
        int desiredAccess,
        int options,
        int reserved);
}
