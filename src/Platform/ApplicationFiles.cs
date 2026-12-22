using System.Text.Json;
using ParentalControl.Application;
using ParentalControl.Configuration;
using ParentalControl.Management;

namespace ParentalControl.Platform;

// What the installation copies to the protected folder. A multi-file build has a folder of its
// own, which is copied whole. The single-file executables of a release can instead sit among
// unrelated files, such as a Downloads folder: only the executable, installed under the name the
// interface runs, and the release files next to it are copied, with the native libraries that
// Linux and macOS keep outside the executable.
public static class ApplicationFiles
{
    // Folders of the files that come with the interface of a release, and the files to take.
    private static readonly (string Folder, string Pattern)[] ReleaseFolders =
    [
        (Path.Combine("Localization", "Locales"), "*.json"),
        (Path.Combine("Assets", "Flags"), "*")
    ];

    // The settings are read like the configuration does, comments and trailing commas included.
    private static readonly JsonDocumentOptions SettingsReadOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    // Copies the application started from executablePath and returns the installed executable.
    // An existing settings file is never replaced: once installed it is the configuration edited
    // from the UI, so reinstalling or updating keeps it. Linux keeps the settings apart from the
    // program (/etc and /opt): settingsDirectory receives them then.
    public static string Deploy(string executablePath, string destinationDirectory, string? settingsDirectory = null)
    {
        var executable = Path.GetFullPath(executablePath);
        var sourceDirectory = Path.GetDirectoryName(executable)!;
        var destination = Path.GetFullPath(destinationDirectory);
        var installedSettings = Path.Combine(
            Path.GetFullPath(settingsDirectory ?? destination),
            InstallationPaths.SettingsFileName);
        var multiFile = IsMultiFileBuild(sourceDirectory);
        var files = multiFile
            ? SelectFolder(sourceDirectory)
            : SelectRelease(sourceDirectory, executable);
        foreach (var (source, relativePath) in files)
        {
            var target = IsSettings(relativePath) ? installedSettings : Path.Combine(destination, relativePath);
            // Reinstalling from the protected folder itself finds its files already in place.
            if (string.Equals(source, target, InstallationPaths.PathComparison) ||
                (string.Equals(target, installedSettings, InstallationPaths.PathComparison) &&
                 File.Exists(target)))
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }

        return Path.Combine(
            destination,
            multiFile ? Path.GetFileName(executable) : InstallationLayout.Current.CliExecutableName);
    }

    // Files written at runtime next to the settings (service status, record of the browser
    // policies, settings backups) belong to an installation, not to the application.
    public static bool IsRuntimeFile(string relativePath)
    {
        if (!string.IsNullOrEmpty(Path.GetDirectoryName(relativePath)))
        {
            return false;
        }

        var name = Path.GetFileName(relativePath);
        return name.StartsWith(InstallationPaths.StatusFileName, InstallationPaths.PathComparison) ||
               name.StartsWith(BrowserPolicyStateFile.FileName, InstallationPaths.PathComparison) ||
               name.StartsWith(InstallationPaths.SettingsFileName + ".", InstallationPaths.PathComparison);
    }

    // A multi-file build keeps the CLI's assembly next to its executable.
    private static bool IsMultiFileBuild(string sourceDirectory)
    {
        return File.Exists(Path.Combine(
            sourceDirectory,
            Path.ChangeExtension(InstallationLayout.Current.CliExecutableName, ".dll")));
    }

    private static List<(string Source, string RelativePath)> SelectFolder(string sourceDirectory)
    {
        return Directory.GetFiles(sourceDirectory, "*", SearchOption.AllDirectories)
            .Select(file => (Source: file, RelativePath: Path.GetRelativePath(sourceDirectory, file)))
            .Where(file => !IsRuntimeFile(file.RelativePath) &&
                           (!IsSettings(file.RelativePath) || IsApplicationSettings(file.Source)))
            .ToList();
    }

    private static List<(string Source, string RelativePath)> SelectRelease(
        string sourceDirectory,
        string executable)
    {
        var files = new List<(string Source, string RelativePath)>
        {
            (executable, InstallationLayout.Current.CliExecutableName)
        };
        // The interface of macOS is an application bundle of its own.
        if (InstallationLayout.Current.InterfaceExecutableName is { } interfaceName &&
            File.Exists(Path.Combine(sourceDirectory, interfaceName)))
        {
            files.Add((Path.Combine(sourceDirectory, interfaceName), interfaceName));
        }

        var settings = Path.Combine(sourceDirectory, InstallationPaths.SettingsFileName);
        if (File.Exists(settings) && IsApplicationSettings(settings))
        {
            files.Add((settings, InstallationPaths.SettingsFileName));
        }

        if (InstallationLayout.Current.NativeLibraryPattern is { } libraries)
        {
            files.AddRange(Directory.GetFiles(sourceDirectory, libraries)
                .Select(file => (file, Path.GetFileName(file))));
        }

        foreach (var (folder, pattern) in ReleaseFolders)
        {
            var path = Path.Combine(sourceDirectory, folder);
            if (Directory.Exists(path))
            {
                files.AddRange(Directory.GetFiles(path, pattern)
                    .Select(file => (file, Path.Combine(folder, Path.GetFileName(file)))));
            }
        }
        return files;
    }

    private static bool IsSettings(string relativePath)
    {
        return string.Equals(relativePath, InstallationPaths.SettingsFileName, InstallationPaths.PathComparison);
    }

    // Only a file with the application's section seeds the installed settings: a release
    // executable in a Downloads folder can sit next to the settings of another program.
    private static bool IsApplicationSettings(string path)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path), SettingsReadOptions);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty(ProtectionOptions.SectionName, out var section) &&
                   section.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
