namespace ParentalControl.Platform;

// The protection runs as root: whoever could change its files could run anything as root. A copy
// keeps the modes of its source, and a folder on a USB stick or a Windows drive gives every file
// 0777, so the installation sets them again: folders and the program 0755, other files 0644.
public static class ProgramFolder
{
    private const UnixFileMode Executable =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
        UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
        UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    private const UnixFileMode Readable =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    // Windows protects the folder with its access rules instead (WindowsRegistration).
    public static void Secure(string directory, string executable)
    {
        if (OperatingSystem.IsWindows() || !Directory.Exists(directory))
        {
            return;
        }

        File.SetUnixFileMode(directory, Executable);
        foreach (var folder in Directory.GetDirectories(directory, "*", SearchOption.AllDirectories))
        {
            File.SetUnixFileMode(folder, Executable);
        }
        foreach (var file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
        {
            File.SetUnixFileMode(file, string.Equals(file, executable, StringComparison.Ordinal) ? Executable : Readable);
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

        File.SetUnixFileMode(directory, Executable);
        foreach (var file in Directory.GetFiles(directory))
        {
            File.SetUnixFileMode(file, string.Equals(file, executable, StringComparison.Ordinal) ? Executable : Readable);
        }
    }
}
