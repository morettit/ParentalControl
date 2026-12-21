using ParentalControl.Management;

namespace ParentalControl.Tests.Emulators;

// defaults of macOS as the labs recorded it (Transcripts/macos/*/browser.txt, sonda.txt and
// tools.txt): booleans and strings written to a domain, a whole domain read back in the text
// format of property lists, a key deleted, and the error for a domain that does not exist.
internal sealed class EmulatedDefaults : IToolEmulator
{
    public const string ToolPath = "/usr/bin/defaults";

    private readonly Dictionary<string, SortedDictionary<string, object>> _domains = new(StringComparer.Ordinal);

    // Domains whose last key was deleted: what defaults prints for them was not recorded.
    private readonly HashSet<string> _emptied = new(StringComparer.Ordinal);

    public string FileName => ToolPath;

    public object? ValueOf(string domain, string key)
    {
        return _domains.TryGetValue(domain, out var values) ? values.GetValueOrDefault(key) : null;
    }

    public bool Supports(IReadOnlyList<string> arguments)
    {
        return arguments switch
        {
            // What defaults prints for a domain whose last key was deleted is not learnt yet.
            ["read", var domain] => !_emptied.Contains(domain),
            ["write", _, _, "-bool" or "-string", _] or ["delete", _, _] => true,
            _ => false
        };
    }

    // Only the domain, a path such as /Library/Managed Preferences/com.google.Chrome, can hold
    // spaces: the key, the type and the value of write are single words, as the key of delete.
    public IReadOnlyList<string> SplitRecorded(string arguments)
    {
        var words = arguments.Split(' ');
        return words[0] switch
        {
            "write" when words.Length >= 5 => [words[0], string.Join(' ', words[1..^3]), .. words[^3..]],
            "delete" when words.Length >= 3 => [words[0], string.Join(' ', words[1..^1]), words[^1]],
            _ => [words[0], string.Join(' ', words[1..])]
        };
    }

    public Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        Assert.Equal(ToolPath, fileName);
        if (!Supports(arguments))
        {
            throw ToolEmulator.NotRecorded("defaults", arguments);
        }

        var domain = arguments[1];
        if (arguments[0] == "write")
        {
            _emptied.Remove(domain);
            if (!_domains.TryGetValue(domain, out var values))
            {
                values = new SortedDictionary<string, object>(StringComparer.Ordinal);
                _domains[domain] = values;
            }
            values[arguments[2]] = arguments[3] == "-bool" ? ParseBoolean(arguments[4]) : arguments[4];
            return Task.FromResult(ToolEmulator.Printed(""));
        }

        if (arguments[0] == "delete")
        {
            // The labs deleted only keys that existed, and never read a domain they had emptied.
            if (!_domains.TryGetValue(domain, out var values) || !values.Remove(arguments[2]))
            {
                throw ToolEmulator.NotRecorded("defaults", arguments);
            }
            if (values.Count == 0)
            {
                _domains.Remove(domain);
                _emptied.Add(domain);
            }
            return Task.FromResult(ToolEmulator.Printed(""));
        }

        if (_emptied.Contains(domain))
        {
            throw ToolEmulator.NotRecorded("defaults", arguments);
        }
        return Task.FromResult(_domains.TryGetValue(domain, out var domainValues)
            ? ToolEmulator.Printed(Print(domainValues))
            : ToolEmulator.Failed($"Domain {domain} does not exist", 1));
    }

    // TRUE, YES and 1 are true, FALSE, NO and 0 false, as defaults(1) documents.
    private static bool ParseBoolean(string value)
    {
        return value.ToUpperInvariant() switch
        {
            "TRUE" or "YES" or "1" => true,
            "FALSE" or "NO" or "0" => false,
            _ => throw ToolEmulator.NotRecorded("defaults", ["write", "-bool", value])
        };
    }

    // As defaults prints a domain: keys in order, quoted unless made of letters and digits,
    // booleans as 1 and 0.
    private static string Print(SortedDictionary<string, object> values)
    {
        return "{\n" +
               string.Concat(values.Select(pair => $"    {Quote(pair.Key)} = {Format(pair.Value)};\n")) +
               "}";
    }

    private static string Format(object value)
    {
        return value is bool flag ? (flag ? "1" : "0") : Quote((string)value);
    }

    private static string Quote(string text)
    {
        return text.Length > 0 && text.All(char.IsAsciiLetterOrDigit)
            ? text
            : "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    }
}
