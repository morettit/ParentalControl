using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ParentalControl.Configuration;
using ParentalControl.Management;

namespace ParentalControl.Application;

// --save-settings <file> --expected-sha256 <hash>: replaces the settings with a file prepared by
// the interface, which on Linux and macOS cannot write them itself and starts the CLI once an
// administrator has authenticated. The file is checked before anything is written, and the
// messages never quote its content.
public static class SettingsCommand
{
    public const int MaxFileSize = 1024 * 1024;

    private const int FailureExitCode = 1;
    private const int InvalidInputExitCode = 2;
    private const int SettingsChangedExitCode = 3;
    private const int AdministratorRequiredExitCode = 5;

    // Read like the configuration does, comments and trailing commas included.
    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static Task<int> SaveAsync(IReadOnlyList<string> args)
    {
        return SaveAsync(
            args,
            InstallationPaths.ResolveSettingsPath(AppContext.BaseDirectory),
            Environment.IsPrivilegedProcess);
    }

    public static async Task<int> SaveAsync(IReadOnlyList<string> args, string settingsPath, bool privileged)
    {
        var source = CliCommandDispatcher.ReadOption(args, "--save-settings");
        var expectedSha256 = CliCommandDispatcher.ReadOption(args, "--expected-sha256");
        if (string.IsNullOrWhiteSpace(source) || expectedSha256 is null)
        {
            await Console.Error.WriteLineAsync(
                "Use --save-settings <file> --expected-sha256 <SHA-256 of the current settings, empty if there are none>.");
            return InvalidInputExitCode;
        }
        if (!privileged)
        {
            await Console.Error.WriteLineAsync("Run this command with administrator rights.");
            return AdministratorRequiredExitCode;
        }

        string json;
        try
        {
            json = ReadSettingsFile(source);
        }
        catch (InvalidDataException exception)
        {
            await Console.Error.WriteLineAsync(exception.Message);
            return InvalidInputExitCode;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await Console.Error.WriteLineAsync($"Could not read {source}.");
            return FailureExitCode;
        }

        try
        {
            FileSettingsWriter.Write(settingsPath, json, expectedSha256);
        }
        catch (SettingsChangedException)
        {
            await Console.Error.WriteLineAsync(
                $"{settingsPath} changed after it was read: load it again and repeat the changes.");
            return SettingsChangedExitCode;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await Console.Error.WriteLineAsync($"Could not save {settingsPath}: {exception.Message}");
            return FailureExitCode;
        }

        await Console.Out.WriteLineAsync($"Settings saved: {settingsPath}");
        return 0;
    }

    // The text of the file, which must be an ordinary file of at most MaxFileSize bytes holding
    // settings that the service can read. InvalidDataException explains what is wrong.
    public static string ReadSettingsFile(string path)
    {
        var file = new FileInfo(Path.GetFullPath(path));
        // A link could make the elevated CLI read a file the user cannot read.
        if (file.LinkTarget is not null)
        {
            throw new InvalidDataException($"{path} is a link: give the file itself.");
        }

        // At most one byte more than allowed is read: the length a device reports is unreliable.
        var content = new byte[MaxFileSize + 1];
        int length;
        using (var stream = file.OpenRead())
        {
            length = stream.ReadAtLeast(content, content.Length, throwOnEndOfStream: false);
        }
        if (length > MaxFileSize)
        {
            throw new InvalidDataException($"{path} is larger than {MaxFileSize} bytes.");
        }

        using var reader = new StreamReader(
            new MemoryStream(content, 0, length),
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true);
        var json = reader.ReadToEnd();
        if (FindProblem(json) is { } problem)
        {
            throw new InvalidDataException($"{path}: {problem}");
        }
        return json;
    }

    // Null when the service can read the settings; otherwise the problem, without the content.
    public static string? FindProblem(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, ReadOptions);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty(ProtectionOptions.SectionName, out var section) ||
                section.ValueKind != JsonValueKind.Object)
            {
                return $"the file has no {ProtectionOptions.SectionName} object.";
            }
        }
        catch (JsonException exception)
        {
            return exception.LineNumber is { } line
                ? $"the file is not valid JSON (line {line + 1})."
                : "the file is not valid JSON.";
        }

        try
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            new ConfigurationBuilder()
                .AddJsonStream(stream)
                .Build()
                .GetSection(ProtectionOptions.SectionName)
                .Get<ProtectionOptions>();
            return null;
        }
        catch (Exception exception) when (exception is FormatException or InvalidOperationException)
        {
            return "a setting has a value of the wrong type, or appears twice.";
        }
    }
}
