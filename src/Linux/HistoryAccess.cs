using ParentalControl.Configuration;
using ParentalControl.Management;

namespace ParentalControl.Linux;

// The history belongs to root and to the group of the administrators, who read it from the
// interface without becoming root (I25): its folders keep that group, with the setgid bit, for the
// files that the protection creates in them, and nobody else may enter them. A history moved
// outside the folder of the protection keeps the rights of its own folder.
public sealed class HistoryAccess(ICommandRunner commands, string stateDirectory)
{
    public const string Getent = "/usr/bin/getent";
    public const string Chgrp = "/usr/bin/chgrp";

    // Debian and Ubuntu give their administrators the group sudo, Fedora wheel.
    public static IReadOnlyList<string> AdministratorGroups { get; } = ["sudo", "wheel"];

    private const UnixFileMode FolderMode =
        UnixFileMode.SetGroup | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
        UnixFileMode.GroupRead | UnixFileMode.GroupExecute;

    private const UnixFileMode FileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead;

    // The group given to the history, or null when the system has none of the administrators.
    public async Task<string?> ShareAsync(TrackingOptions tracking, CancellationToken cancellationToken = default)
    {
        var group = await FindAdministratorGroupAsync(cancellationToken);
        if (group is null)
        {
            return null;
        }

        foreach (var folder in Folders(tracking))
        {
            Directory.CreateDirectory(folder);
            // The folder and what an earlier version of the protection already wrote in it.
            var result = await commands.RunAsync(Chgrp, ["-R", group, folder], cancellationToken);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    $"chgrp -R {group} {folder} exited with code {result.ExitCode}: {result.StandardError.Trim()}");
            }
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(folder, FolderMode);
                foreach (var file in Directory.GetFiles(folder))
                {
                    File.SetUnixFileMode(file, FileMode);
                }
            }
        }
        return group;
    }

    private async Task<string?> FindAdministratorGroupAsync(CancellationToken cancellationToken)
    {
        foreach (var group in AdministratorGroups)
        {
            if ((await commands.RunAsync(Getent, ["group", group], cancellationToken)).ExitCode == 0)
            {
                return group;
            }
        }
        return null;
    }

    private IEnumerable<string> Folders(TrackingOptions tracking)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(stateDirectory)) + Path.DirectorySeparatorChar;
        return new[]
            {
                Path.GetDirectoryName(Path.GetFullPath(tracking.DatabasePath)) ?? "",
                Path.GetFullPath(tracking.BackupDirectory)
            }
            .Select(Path.TrimEndingDirectorySeparator)
            .Where(folder => folder.StartsWith(root, InstallationPaths.PathComparison))
            .Distinct(StringComparer.Ordinal);
    }
}
