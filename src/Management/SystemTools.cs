namespace ParentalControl.Management;

public static class SystemTools
{
    // Windows tools are always started from the system directory: a bare name would also be
    // searched in the application and working directories, which may be writable by users.
    // Linux and macOS tools are named by their absolute path: a bare name would be looked up in
    // PATH, which the user who starts the CLI controls.
    public static string Resolve(string fileName)
    {
        if (!OperatingSystem.IsWindows())
        {
            return Path.IsPathRooted(fileName)
                ? fileName
                : throw new ArgumentException($"{fileName} must be an absolute path.", nameof(fileName));
        }

        if (Path.IsPathRooted(fileName) ||
            fileName.Contains(Path.DirectorySeparatorChar) ||
            fileName.Contains(Path.AltDirectorySeparatorChar))
        {
            return fileName;
        }

        var executable = Path.HasExtension(fileName)
            ? fileName
            : fileName + ".exe";
        return executable.Equals("powershell.exe", StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", executable)
            : Path.Combine(Environment.SystemDirectory, executable);
    }
}