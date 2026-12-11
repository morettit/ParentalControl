using ParentalControl.Configuration;
using ParentalControl.UI.WPF.Localization;

namespace ParentalControl.UI.WPF;

// Categories shipped with the application keep a fixed key, which is also the value stored in
// the tracking history; the interface shows their translated name and description instead.
// Custom categories are named freely by the user and are shown as they are.
public static class CategoryCatalog
{
    private static readonly string[] Predefined =
        ["adult", "gambling", "malware", "fakenews", "bypass", "social", "tracking"];

    private static readonly string[] Recommended =
        ["adult", "gambling", "malware", "fakenews", "bypass"];

    public static IReadOnlyList<string> PredefinedKeys => Predefined;

    public static IReadOnlyList<string> RecommendedKeys => Recommended;

    public static bool IsPredefined(string key)
    {
        return TryGetCanonicalKey(Predefined, key, out _);
    }

    public static bool IsRecommended(string key)
    {
        return TryGetCanonicalKey(Recommended, key, out _);
    }

    // Predefined keys and the manual category cannot be used as custom category names:
    // they would merge into, or hide, the history of an existing category.
    public static bool IsReserved(string name)
    {
        var trimmed = name.Trim();
        return IsPredefined(trimmed) ||
               trimmed.Equals(ProtectionOptions.ManualCategory, StringComparison.OrdinalIgnoreCase);
    }

    public static int GetOrder(string key)
    {
        var index = Array.FindIndex(
            Predefined,
            predefined => predefined.Equals(key, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? Predefined.Length : index;
    }

    public static string GetDisplayName(string key)
    {
        if (TryGetCanonicalKey(Predefined, key, out var canonical))
        {
            return UiStrings.Get("CategoryName." + canonical);
        }
        return key.Equals(ProtectionOptions.ManualCategory, StringComparison.OrdinalIgnoreCase)
            ? UiStrings.Get("CategoryName." + ProtectionOptions.ManualCategory)
            : key;
    }

    public static string GetDescription(string key)
    {
        return TryGetCanonicalKey(Predefined, key, out var canonical)
            ? UiStrings.Get("CategoryDescription." + canonical)
            : UiStrings.Get("CustomCategoryDescription");
    }

    private static bool TryGetCanonicalKey(string[] keys, string key, out string canonical)
    {
        canonical = keys.FirstOrDefault(candidate =>
            candidate.Equals(key.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "";
        return canonical.Length > 0;
    }
}
