namespace ParentalControl.Tracking;

// The blocks in force for the people at the computer: all of them, or only the categories
// blocked for everyone while exempt users are the ones signed in. The user is the one of the
// active session, recorded with each blocked request.
public sealed class FilterScope
{
    private readonly HashSet<string> _everyoneCategories;

    public FilterScope(
        bool isComplete,
        IEnumerable<string> everyoneCategories,
        string userSid = "",
        string userName = "")
    {
        IsComplete = isComplete;
        _everyoneCategories = new HashSet<string>(
            everyoneCategories
                .Where(category => !string.IsNullOrWhiteSpace(category))
                .Select(category => category.Trim()),
            StringComparer.OrdinalIgnoreCase);
        UserSid = userSid;
        UserName = userName;
    }

    public static FilterScope Complete { get; } = new(true, []);

    public bool IsComplete { get; }

    public IReadOnlyCollection<string> EveryoneCategories => _everyoneCategories;

    public string UserSid { get; }

    public string UserName { get; }

    public bool Includes(string category)
    {
        return IsComplete || _everyoneCategories.Contains(category);
    }

    // True when both scopes block the same categories, whoever the user is.
    public bool HasSameRules(FilterScope other)
    {
        return IsComplete == other.IsComplete &&
               (IsComplete || _everyoneCategories.SetEquals(other._everyoneCategories));
    }

    public bool HasSameUser(FilterScope other)
    {
        return string.Equals(UserSid, other.UserSid, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(UserName, other.UserName, StringComparison.Ordinal);
    }
}
