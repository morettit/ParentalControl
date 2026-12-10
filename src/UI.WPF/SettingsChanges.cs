namespace ParentalControl.UI.WPF;

public enum SettingsChangeKind
{
    Field,
    Category,
    Site
}

public sealed record SettingsChange(SettingsChangeKind Kind, string Key);

public sealed record CategorySnapshot(int Id, string Name, bool Enabled, string Urls);

// The editable settings at one point in time: comparing the saved snapshot with the current
// one tells whether there is something to save and what changed.
public sealed record SettingsSnapshot(
    IReadOnlyDictionary<string, string> Fields,
    IReadOnlyList<CategorySnapshot> Categories,
    IReadOnlyList<string> BlockedDomains)
{
    public static SettingsSnapshot Empty { get; } = new(
        new Dictionary<string, string>(),
        [],
        []);

    public static IReadOnlyList<SettingsChange> Compare(
        SettingsSnapshot saved,
        SettingsSnapshot current)
    {
        var changes = new List<SettingsChange>();
        foreach (var (field, value) in current.Fields)
        {
            if (!saved.Fields.TryGetValue(field, out var previous) ||
                !string.Equals(previous, value, StringComparison.Ordinal))
            {
                changes.Add(new SettingsChange(SettingsChangeKind.Field, field));
            }
        }

        // Categories are matched by identity, so renaming a custom category is one change.
        var savedCategories = saved.Categories.ToDictionary(category => category.Id);
        foreach (var category in current.Categories)
        {
            if (!savedCategories.Remove(category.Id, out var previous) || previous != category)
            {
                changes.Add(new SettingsChange(SettingsChangeKind.Category, category.Name));
            }
        }
        changes.AddRange(savedCategories.Values.Select(removed =>
            new SettingsChange(SettingsChangeKind.Category, removed.Name)));

        var savedSites = saved.BlockedDomains.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var currentSites = current.BlockedDomains.ToHashSet(StringComparer.OrdinalIgnoreCase);
        changes.AddRange(current.BlockedDomains
            .Where(site => !savedSites.Contains(site))
            .Select(site => new SettingsChange(SettingsChangeKind.Site, site)));
        changes.AddRange(saved.BlockedDomains
            .Where(site => !currentSites.Contains(site))
            .Select(site => new SettingsChange(SettingsChangeKind.Site, site)));
        return changes;
    }
}
