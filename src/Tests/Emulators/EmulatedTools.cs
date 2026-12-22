using ParentalControl.Management;

namespace ParentalControl.Tests.Emulators;

// The system tools of one computer: each command goes to the emulator of its tool, named by the
// absolute path that the adapters must use. Records the commands as "tool argument argument".
internal sealed class EmulatedTools(params IToolEmulator[] tools) : ICommandRunner
{
    public List<string> Calls { get; } = [];

    public Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        Calls.Add(string.Join(' ', [Path.GetFileName(fileName), .. arguments]));
        var tool = tools.FirstOrDefault(emulator => emulator.FileName == fileName)
                   ?? throw new NotSupportedException($"No emulator answers for {fileName}.");
        return tool.RunAsync(fileName, arguments, cancellationToken);
    }
}
