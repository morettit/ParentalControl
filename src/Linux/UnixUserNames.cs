using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ParentalControl.Linux;

// The sign-in name of an account, from the accounts database of the system (getpwuid_r reads
// /etc/passwd, LDAP or whatever NSS is configured with). Names change rarely: each is kept once
// found, and an account that cannot be found is asked again next time.
[SupportedOSPlatform("linux")]
public static partial class UnixUserNames
{
    // Larger than the struct of glibc (48 bytes on 64-bit systems), whose first field is the name.
    private const int EntrySize = 128;
    private const int BufferSize = 16 * 1024;

    private static readonly ConcurrentDictionary<uint, string> Names = new();

    public static string? Resolve(uint uid)
    {
        if (Names.TryGetValue(uid, out var known))
        {
            return known;
        }

        var name = Lookup(uid);
        if (name is not null)
        {
            Names[uid] = name;
        }
        return name;
    }

    private static string? Lookup(uint uid)
    {
        var entry = Marshal.AllocHGlobal(EntrySize);
        var buffer = Marshal.AllocHGlobal(BufferSize);
        try
        {
            return getpwuid_r(uid, entry, buffer, BufferSize, out var result) == 0 && result != IntPtr.Zero
                ? Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(result))
                : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
            Marshal.FreeHGlobal(entry);
        }
    }

    [LibraryImport("libc")]
    private static partial int getpwuid_r(uint uid, IntPtr entry, IntPtr buffer, nuint size, out IntPtr result);
}
