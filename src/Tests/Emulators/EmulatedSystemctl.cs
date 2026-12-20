using System.Globalization;
using System.Text.RegularExpressions;
using ParentalControl.Management;

namespace ParentalControl.Tests.Emulators;

// systemctl as the labs recorded it with systemd 255, 257 and 259 (M28): a unit from unknown to
// enabled, active, stopped, disabled and removed. A unit exists while its file does; enabling
// links it into multi-user.target.wants. From systemd 257 the messages quote their paths.
internal sealed partial class EmulatedSystemctl(int version, Func<string, string?> unitFile) : IToolEmulator
{
    public const string ToolPath = "/usr/bin/systemctl";
    private const string Wants = "/etc/systemd/system/multi-user.target.wants/";

    private readonly HashSet<string> _enabled = new(StringComparer.Ordinal);
    private readonly HashSet<string> _active = new(StringComparer.Ordinal);

    public string FileName => ToolPath;

    public int Version => version;

    public bool IsEnabled(string unit)
    {
        return _enabled.Contains(unit);
    }

    public bool IsActive(string unit)
    {
        return _active.Contains(unit);
    }

    // The major version that `systemctl --version` printed in a transcript.
    public static int VersionOf(IEnumerable<TranscriptEntry> entries)
    {
        var printed = entries.First(entry => entry.Tool == "systemctl" && entry.Arguments.SequenceEqual(["--version"]));
        return int.Parse(VersionLine().Match(printed.Output).Groups[1].Value, CultureInfo.InvariantCulture);
    }

    public bool Supports(IReadOnlyList<string> arguments)
    {
        return arguments is ["daemon-reload"]
            or ["is-enabled", "--quiet", _] or ["is-active", "--quiet", _]
            or ["enable", "--now", _] or ["disable", "--now", _]
            or ["start", _] or ["stop", _] or ["restart", _];
    }

    public IReadOnlyList<string> SplitRecorded(string arguments)
    {
        return arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    public Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        if (!Supports(arguments))
        {
            throw ToolEmulator.NotRecorded("systemctl", arguments);
        }

        var unit = arguments[^1];
        var file = unitFile(unit);
        return Task.FromResult(arguments switch
        {
            ["daemon-reload"] => Success(),
            ["is-enabled", ..] => new CommandResult(file is null ? 4 : _enabled.Contains(unit) ? 0 : 1, "", ""),
            ["is-active", ..] => IsActive(unit, file, arguments),
            ["enable", ..] => Enable(unit, file, arguments),
            ["disable", ..] => Disable(unit, file),
            ["stop", _] => Stop(unit, file),
            _ => Start(unit, file, arguments)
        });
    }

    private CommandResult IsActive(string unit, string? file, IReadOnlyList<string> arguments)
    {
        if (file is null)
        {
            return _active.Contains(unit)
                ? throw ToolEmulator.NotRecorded("systemctl", arguments)
                : new CommandResult(4, "", "");
        }
        return new CommandResult(_active.Contains(unit) ? 0 : 3, "", "");
    }

    private CommandResult Enable(string unit, string? file, IReadOnlyList<string> arguments)
    {
        if (file is null)
        {
            throw ToolEmulator.NotRecorded("systemctl", arguments);
        }

        _active.Add(unit);
        return _enabled.Add(unit)
            ? Notice($"Created symlink {Quote(Wants + unit)} → {Quote(file)}.")
            : Success();
    }

    private CommandResult Disable(string unit, string? file)
    {
        if (file is null)
        {
            return ToolEmulator.Failed(
                version < 257
                    ? $"Failed to disable unit: Unit file {unit} does not exist."
                    : $"Failed to disable unit: Unit {unit} does not exist",
                1);
        }

        _active.Remove(unit);
        if (!_enabled.Remove(unit))
        {
            return Success();
        }
        var link = Wants + unit;
        return Notice(version < 257 ? $"Removed \"{link}\"." : $"Removed '{link}'.");
    }

    private CommandResult Stop(string unit, string? file)
    {
        if (file is null && !_active.Contains(unit))
        {
            return ToolEmulator.Failed($"Failed to stop {unit}: Unit {unit} not loaded.", 5);
        }
        _active.Remove(unit);
        return Success();
    }

    private CommandResult Start(string unit, string? file, IReadOnlyList<string> arguments)
    {
        if (file is null)
        {
            throw ToolEmulator.NotRecorded("systemctl", arguments);
        }
        _active.Add(unit);
        return Success();
    }

    private string Quote(string path)
    {
        return version < 257 ? path : $"'{path}'";
    }

    private static CommandResult Success()
    {
        return new CommandResult(0, "", "");
    }

    // systemctl reports the links it created or removed on the error stream.
    private static CommandResult Notice(string message)
    {
        return new CommandResult(0, "", message + "\n");
    }

    [GeneratedRegex(@"^systemd (\d+) ")]
    private static partial Regex VersionLine();
}
