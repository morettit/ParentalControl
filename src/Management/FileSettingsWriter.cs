using System.Globalization;
using System.Security.Cryptography;

namespace ParentalControl.Management;

// Saves appsettings.json, for the interface and for the CLI. The file is replaced atomically, so
// the service never reads a half-written configuration; the previous version is kept as a
// timestamped backup, with the newest backups up to MaxBackups.
public static class FileSettingsWriter
{
    public const int MaxBackups = 10;

    // With expectedSha256 the file must still have that SHA-256, empty when it did not exist:
    // otherwise nothing is written and SettingsChangedException reports the change.
    public static void Write(string settingsPath, string json, string? expectedSha256 = null)
    {
        if (expectedSha256 is not null &&
            !string.Equals(ComputeSha256(settingsPath), expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new SettingsChangedException(settingsPath);
        }

        if (File.Exists(settingsPath))
        {
            var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            File.Copy(settingsPath, $"{settingsPath}.backup-{stamp}", overwrite: true);
            PruneBackups(settingsPath);
        }

        var temporaryPath = settingsPath + ".tmp";
        File.WriteAllText(temporaryPath, json);
        try
        {
            // The interface of every user reads the settings; only administrators change them.
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(
                    temporaryPath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            }
            File.Move(temporaryPath, settingsPath, overwrite: true);
        }
        catch
        {
            File.Delete(temporaryPath);
            throw;
        }
    }

    // The SHA-256 of the file in hexadecimal, empty when the file does not exist.
    public static string ComputeSha256(string path)
    {
        return File.Exists(path)
            ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))
            : "";
    }

    private static void PruneBackups(string settingsPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(settingsPath))!;
        foreach (var backup in Directory
                     .GetFiles(directory, Path.GetFileName(settingsPath) + ".backup-*")
                     .OrderByDescending(path => path, StringComparer.Ordinal)
                     .Skip(MaxBackups))
        {
            File.Delete(backup);
        }
    }
}

// The settings changed after the caller read them: writing would undo those changes.
public sealed class SettingsChangedException(string settingsPath)
    : IOException($"{settingsPath} changed after it was read.")
{
    public string SettingsPath { get; } = settingsPath;
}
