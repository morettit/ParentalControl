using ParentalControl.Management;

namespace ParentalControl.UI;

// Replaces appsettings.json atomically and keeps a timestamped backup (FileSettingsWriter).
public interface ISettingsWriter
{
    // True when saving asks an administrator to authenticate: on Linux and macOS an interface never
    // runs as root.
    bool RequiresElevation { get; }

    // False when the user cancels the authentication. expectedSha256 is the SHA-256 the
    // file had when it was loaded, empty if it did not exist, null if it could not be read:
    // SettingsChangedException when the file changed since. IOException or
    // UnauthorizedAccessException when it cannot be written.
    Task<bool> WriteAsync(
        string settingsPath,
        string json,
        string? expectedSha256,
        CancellationToken cancellationToken = default);
}

// The interface writes the file itself: on Windows the installed settings can be changed by an
// administrator, who restarts the interface elevated when needed.
public sealed class DirectSettingsWriter : ISettingsWriter
{
    public static DirectSettingsWriter Instance { get; } = new();

    public bool RequiresElevation => false;

    public Task<bool> WriteAsync(
        string settingsPath,
        string json,
        string? expectedSha256,
        CancellationToken cancellationToken = default)
    {
        FileSettingsWriter.Write(settingsPath, json, expectedSha256);
        return Task.FromResult(true);
    }
}

// Starts the CLI next to the interface with the rights of an administrator, who authenticates
// first: polkit on Linux (M13), the authentication window of macOS (M18).
public interface IElevatedCli
{
    // The exit code and the output of the CLI, or null when the user cancelled the authentication.
    Task<CommandResult?> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken = default);
}

// Linux and macOS: the settings of a copy that the user owns, such as an extracted archive, are
// written directly; the installed ones belong to root and go through the elevated CLI, which
// would otherwise leave files of root among those of the user.
public sealed class UnixSettingsWriter(ISettingsWriter elevated, Func<string, bool> canModify) : ISettingsWriter
{
    public bool RequiresElevation => true;

    public Task<bool> WriteAsync(
        string settingsPath,
        string json,
        string? expectedSha256,
        CancellationToken cancellationToken = default)
    {
        return canModify(settingsPath)
            ? DirectSettingsWriter.Instance.WriteAsync(settingsPath, json, expectedSha256, cancellationToken)
            : elevated.WriteAsync(settingsPath, json, expectedSha256, cancellationToken);
    }
}

// Linux and macOS: the edited settings go to a file of the user, which the elevated CLI checks
// and saves with --save-settings once an administrator has authenticated.
public sealed class ElevatedSettingsWriter(IElevatedCli cli, Func<string> temporaryDirectory) : ISettingsWriter
{
    // The exit codes of --save-settings.
    private const int Saved = 0;
    private const int SettingsChanged = 3;
    private const int AdministratorRequired = 5;

    public ElevatedSettingsWriter(IElevatedCli cli) : this(cli, UserTemporaryDirectory)
    {
    }

    public bool RequiresElevation => true;

    // $XDG_RUNTIME_DIR belongs to the user alone; macOS gives every user a $TMPDIR of their own.
    public static string UserTemporaryDirectory()
    {
        return Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtime
            ? runtime
            : Path.GetTempPath();
    }

    public async Task<bool> WriteAsync(
        string settingsPath,
        string json,
        string? expectedSha256,
        CancellationToken cancellationToken = default)
    {
        // Without a SHA-256 from the load, the file is replaced whatever it holds, as on Windows.
        expectedSha256 ??= FileSettingsWriter.ComputeSha256(settingsPath);
        var file = Path.Combine(temporaryDirectory(), $"parentalcontrol-settings-{Guid.NewGuid():N}.json");
        try
        {
            await using (var stream = new FileStream(file, CreateOptions()))
            await using (var writer = new StreamWriter(stream))
            {
                await writer.WriteAsync(json.AsMemory(), cancellationToken);
            }

            var result = await cli.RunAsync(
                ["--save-settings", file, "--expected-sha256", expectedSha256],
                cancellationToken);
            var exitCode = result?.ExitCode;
            return exitCode switch
            {
                null => false,
                Saved => true,
                SettingsChanged => throw new SettingsChangedException(settingsPath),
                AdministratorRequired => throw new UnauthorizedAccessException(
                    $"Saving {settingsPath} needs the rights of an administrator."),
                _ => throw new IOException($"The CLI could not save {settingsPath} (exit code {exitCode}).")
            };
        }
        finally
        {
            File.Delete(file);
        }
    }

    // A new file that only its owner can read and write: never one that exists already.
    private static FileStreamOptions CreateOptions()
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }
        return options;
    }
}
