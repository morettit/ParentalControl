using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using ParentalControl.Platform;

namespace ParentalControl.MacOS;

// Who is at the computer, from the dynamic store of the System Configuration framework: the
// console user, as fast user switching knows it. It starts no process, so it suits a check every
// few seconds. The decisions are in MacConsoleSession, which the tests check everywhere.
[SupportedOSPlatform("macos")]
public sealed partial class MacConsoleSessions : IUserSessionSource
{
    private const string SystemConfiguration =
        "/System/Library/Frameworks/SystemConfiguration.framework/SystemConfiguration";
    private const string CoreFoundation =
        "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    // kCFStringEncodingUTF8.
    private const uint Utf8 = 0x08000100;

    public IReadOnlyList<UserSession> GetSessions()
    {
        var name = SCDynamicStoreCopyConsoleUser(IntPtr.Zero, out var uid, out _);
        if (name == IntPtr.Zero)
        {
            return [];
        }

        try
        {
            var buffer = new byte[1024];
            var user = CFStringGetCString(name, buffer, buffer.Length, Utf8)
                ? Encoding.UTF8.GetString(buffer, 0, Math.Max(0, Array.IndexOf(buffer, (byte)0)))
                : null;
            return MacConsoleSession.ToUserSessions(user, uid);
        }
        finally
        {
            CFRelease(name);
        }
    }

    [LibraryImport(SystemConfiguration)]
    private static partial IntPtr SCDynamicStoreCopyConsoleUser(IntPtr store, out uint uid, out uint gid);

    [LibraryImport(CoreFoundation)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool CFStringGetCString(IntPtr value, [Out] byte[] buffer, nint size, uint encoding);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(IntPtr value);
}
