using System.Text.Json;
using System.Text.Json.Serialization;

namespace ParentalControl.Application;

// What the protection changed in each profile, so that it can undo exactly that: the values it
// set, with the value each one replaced, and the keys it created. Profiles are keyed by SID.
public sealed class BrowserPolicyState
{
    public Dictionary<string, BrowserPolicyProfile> Profiles { get; set; } = [];

    public BrowserPolicyProfile? Find(string sid)
    {
        return Profiles.GetValueOrDefault(Normalize(sid));
    }

    public BrowserPolicyProfile GetOrAdd(string sid)
    {
        var key = Normalize(sid);
        if (!Profiles.TryGetValue(key, out var profile))
        {
            profile = new BrowserPolicyProfile();
            Profiles[key] = profile;
        }
        return profile;
    }

    public static string Normalize(string sid)
    {
        return sid.Trim().ToUpperInvariant();
    }
}

public sealed class BrowserPolicyProfile
{
    public List<BrowserPolicyChange> Values { get; set; } = [];

    public List<string> CreatedKeys { get; set; } = [];

    // Keys that existed before and were given the security of the protection.
    public List<BrowserPolicyKeySecurity> ProtectedKeys { get; set; } = [];

    // Browsers last seen installed for this account only.
    public List<string> Browsers { get; set; } = [];

    // Every policy was read back in place at the last check of the account.
    public bool Locked { get; set; }

    [JsonIgnore]
    public bool IsEmpty => !Locked &&
                           Values.Count == 0 &&
                           CreatedKeys.Count == 0 &&
                           ProtectedKeys.Count == 0 &&
                           Browsers.Count == 0;

    [JsonIgnore]
    public bool HasChanges => Values.Count > 0 || CreatedKeys.Count > 0 || ProtectedKeys.Count > 0;
}

public sealed class BrowserPolicyKeySecurity
{
    public string Key { get; set; } = "";

    // The owner and permissions the key had, in SDDL; empty when they could not be read.
    public string Previous { get; set; } = "";
}

public sealed class BrowserPolicyChange
{
    public string Key { get; set; } = "";

    public string Name { get; set; } = "";

    public RegistryData Value { get; set; } = new();

    // The value found before the protection set its own; null when there was none.
    public RegistryData? Previous { get; set; }
}

// A string or 32-bit number value, as stored in the registry by the browser policies.
public sealed class RegistryData
{
    public string? Text { get; set; }

    public int? Number { get; set; }

    public static RegistryData? From(object? value)
    {
        return value switch
        {
            string text => new RegistryData { Text = text },
            int number => new RegistryData { Number = number },
            _ => null
        };
    }

    public object? ToValue()
    {
        return (object?)Text ?? Number;
    }

    public bool Matches(object? value)
    {
        return Equals(ToValue(), value);
    }
}

// Kept next to the settings, where only the protection and the administrators can write.
public sealed class BrowserPolicyStateFile(string path)
{
    public const string FileName = "browser-policies.json";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public string Path { get; } = System.IO.Path.GetFullPath(path);

    // A missing or unreadable file means that nothing was changed yet.
    public BrowserPolicyState Read()
    {
        try
        {
            return File.Exists(Path)
                ? JsonSerializer.Deserialize<BrowserPolicyState>(File.ReadAllText(Path)) ?? new BrowserPolicyState()
                : new BrowserPolicyState();
        }
        catch (JsonException)
        {
            return new BrowserPolicyState();
        }
    }

    // Replaced atomically; with nothing left to undo the file is removed.
    public void Write(BrowserPolicyState state)
    {
        if (state.Profiles.Values.All(profile => profile.IsEmpty))
        {
            File.Delete(Path);
            return;
        }

        var temporaryPath = Path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(state, Indented));
        File.Move(temporaryPath, Path, overwrite: true);
    }
}
