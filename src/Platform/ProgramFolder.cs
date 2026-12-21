using System.Runtime.InteropServices;

namespace ParentalControl.Platform;

// The protection runs as root: whoever could change its files could run anything as root. A copy
// keeps the modes of its source, and a folder on a USB stick or a Windows drive gives every file
// 0777, so the installation sets them again: folders and the program 0755, other files 0644. On
// macOS a copy can also keep its owner, because File.Copy clones the file: the files go to root,
// whoever unpacked the release; their group stays.
public static partial class ProgramFolder
{
    private const UnixFileMode Executable =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
        UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
        UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    private const UnixFileMode Readable =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    // The group of chown that stays as it is.
    private const uint SameGroup = uint.MaxValue;

    // Windows protects the folder with its access rules instead (WindowsRegistration).
    public static void Secure(string directory, string executable)
    {
        if (OperatingSystem.IsWindows() || !Directory.Exists(directory))
        {
            return;
        }

        Protect(directory, Executable);
        foreach (var folder in Directory.GetDirectories(directory, "*", SearchOption.AllDirectories))
        {
            Protect(folder, Executable);
        }
        foreach (var file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
        {
            Protect(file, string.Equals(file, executable, StringComparison.Ordinal) ? Executable : Readable);
        }
    }

    // On macOS the history and the lists live in subfolders of the folder of the program, which
    // the protection keeps for root and the group of the folder: only the folder and its files
    // change.
    public static void SecureFiles(string directory, string executable)
    {
        if (OperatingSystem.IsWindows() || !Directory.Exists(directory))
        {
            return;
        }

        Protect(directory, Executable);
        foreach (var file in Directory.GetFiles(directory))
        {
            Protect(file, string.Equals(file, executable, StringComparison.Ordinal) ? Executable : Readable);
        }
    }

    // Only root can give a file to root: the installation always runs as root, the tests do not.
    private static void Protect(string path, UnixFileMode mode)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        if (Environment.IsPrivilegedProcess && chown(path, 0, SameGroup) != 0)
        {
            throw new IOException($"Could not give {path} to root: error {Marshal.GetLastPInvokeError()}.");
        }
        File.SetUnixFileMode(path, mode);
    }

    [LibraryImport("libc", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int chown(string path, uint owner, uint group);
}
