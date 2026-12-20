using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ParentalControl.Tests.Emulators;

// A command recorded by the labs (packaging/*/lab), with what it printed and its exit code when
// the lab kept it. Format 1, the transcripts of phase 0, joined the arguments with spaces and
// kept the errors together with the output; format 2 quotes the arguments like the shell and
// keeps the errors apart, after a [stderr] line.
internal sealed record TranscriptEntry(
    int Format,
    string CommandLine,
    IReadOnlyList<string> Words,
    string Output,
    string? Errors,
    int? ExitCode)
{
    // The tool, without the sudo the labs needed where the protection runs as root.
    public string Tool => Path.GetFileName(Words[0]);

    public IReadOnlyList<string> Arguments => Words.Skip(1).ToArray();

    // The text after the tool, as a format 1 transcript wrote it.
    public string RecordedArguments
    {
        get
        {
            var command = CommandLine.StartsWith("sudo ", StringComparison.Ordinal) ? CommandLine[5..] : CommandLine;
            var space = command.IndexOf(' ', StringComparison.Ordinal);
            return space < 0 ? "" : command[(space + 1)..];
        }
    }
}

internal static partial class Transcript
{
    public const string Format2Header = "# transcript format 2";

    // The transcripts kept in src/Tests/Transcripts, or a fresh recording when the Transcripts
    // workflow sets PARENTALCONTROL_TRANSCRIPTS: <root>/<system>/<machine>/<scenario>.txt.
    public static string Root =>
        Environment.GetEnvironmentVariable("PARENTALCONTROL_TRANSCRIPTS") is { Length: > 0 } root
            ? root
            : Path.Combine(AppContext.BaseDirectory, "Transcripts");

    // The machines with a recording of the scenario.
    public static IEnumerable<string> Machines(string system, string scenario)
    {
        var directory = Path.Combine(Root, system);
        return Directory.Exists(directory)
            ? Directory.GetDirectories(directory)
                .Where(machine => File.Exists(Path.Combine(machine, scenario + ".txt")))
                .Select(machine => Path.GetFileName(machine))
                .Order(StringComparer.Ordinal)
            : [];
    }

    public static IReadOnlyList<TranscriptEntry> Load(string system, string machine, string scenario)
    {
        return Parse(File.ReadAllText(Path.Combine(Root, system, machine, scenario + ".txt")));
    }

    // Lines before the first command and between an [exit] line and the next command are notes of
    // the lab, not output.
    public static IReadOnlyList<TranscriptEntry> Parse(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var format = lines[0].TrimEnd() == Format2Header ? 2 : 1;
        var entries = new List<TranscriptEntry>();
        string? command = null;
        var output = new List<string>();
        List<string>? errors = null;

        void Finish(int? exitCode)
        {
            if (command is not null)
            {
                entries.Add(new TranscriptEntry(
                    format,
                    command,
                    SplitCommand(command, format),
                    string.Join('\n', output).TrimEnd('\n'),
                    errors is null ? null : string.Join('\n', errors).TrimEnd('\n'),
                    exitCode));
            }
            command = null;
            output = [];
            errors = null;
        }

        foreach (var line in lines)
        {
            if (line.StartsWith("$ ", StringComparison.Ordinal))
            {
                Finish(null);
                command = line[2..];
            }
            else if (command is not null && ExitLine().Match(line) is { Success: true } exit)
            {
                Finish(int.Parse(exit.Groups[1].Value, CultureInfo.InvariantCulture));
            }
            else if (command is not null && format == 2 && errors is null && line == "[stderr]")
            {
                errors = [];
            }
            else if (command is not null)
            {
                (errors ?? output).Add(line);
            }
        }
        Finish(null);
        return entries;
    }

    // Line endings, spaces at the end of lines, blank lines around the text, and the time and
    // process stamp that defaults writes before its errors.
    public static string Normalize(string? text)
    {
        var lines = (text ?? "")
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Select(line => line.TrimEnd())
            .Where(line => !DefaultsStamp().IsMatch(line));
        return string.Join('\n', lines).Trim('\n');
    }

    // The words of a command line quoted by bash's printf %q: backslashes, single quotes, double
    // quotes and $'...'.
    public static IReadOnlyList<string> SplitShellWords(string line)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        var inWord = false;
        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];
            if (character is ' ' or '\t')
            {
                if (inWord)
                {
                    words.Add(word.ToString());
                    word.Clear();
                    inWord = false;
                }
                continue;
            }

            inWord = true;
            if (character == '\\' && index + 1 < line.Length)
            {
                word.Append(line[++index]);
            }
            else if (character == '\'')
            {
                while (++index < line.Length && line[index] != '\'')
                {
                    word.Append(line[index]);
                }
            }
            else if (character == '"')
            {
                while (++index < line.Length && line[index] != '"')
                {
                    if (line[index] == '\\' && index + 1 < line.Length && line[index + 1] is '"' or '\\' or '$' or '`')
                    {
                        index++;
                    }
                    word.Append(line[index]);
                }
            }
            else if (character == '$' && index + 1 < line.Length && line[index + 1] == '\'')
            {
                index++;
                while (++index < line.Length && line[index] != '\'')
                {
                    word.Append(line[index] == '\\' && index + 1 < line.Length
                        ? line[++index] switch { 'n' => '\n', 't' => '\t', 'r' => '\r', var other => other }
                        : line[index]);
                }
            }
            else
            {
                word.Append(character);
            }
        }
        if (inWord)
        {
            words.Add(word.ToString());
        }
        return words;
    }

    private static IReadOnlyList<string> SplitCommand(string command, int format)
    {
        var words = format == 2 ? SplitShellWords(command) : command.Split(' ');
        return words.Count > 1 && words[0] == "sudo" ? words.Skip(1).ToArray() : words;
    }

    [GeneratedRegex(@"^\[exit (\d+)\]$")]
    private static partial Regex ExitLine();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3} defaults\[\d+:\d+\]$")]
    private static partial Regex DefaultsStamp();
}
