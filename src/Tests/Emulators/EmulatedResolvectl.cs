using ParentalControl.Management;

namespace ParentalControl.Tests.Emulators;

// resolvectl of systemd-resolved as the labs recorded it (M28): flushing the cache works while
// the resolver runs; otherwise D-Bus cannot start it and the command fails.
internal sealed class EmulatedResolvectl(bool running) : IToolEmulator
{
    public const string ToolPath = "/usr/bin/resolvectl";

    public string FileName => ToolPath;

    public bool Supports(IReadOnlyList<string> arguments)
    {
        return arguments is ["flush-caches"];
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
            throw ToolEmulator.NotRecorded("resolvectl", arguments);
        }
        return Task.FromResult(running
            ? new CommandResult(0, "", "")
            : ToolEmulator.Failed(
                "Failed to flush caches: Could not activate remote peer 'org.freedesktop.resolve1': startup job failed",
                1));
    }
}
