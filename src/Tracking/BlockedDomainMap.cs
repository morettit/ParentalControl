namespace ParentalControl.Tracking;

// The blocked domains with every category that lists them. Most domains belong to a single
// category, so each domain points to a shared combination of categories instead of a list of
// its own: the map stays as small as a plain domain -> category dictionary.
public sealed class BlockedDomainMap
{
    private readonly Dictionary<string, int> _combinationByDomain;
    private readonly string[][] _combinations;

    private BlockedDomainMap(Dictionary<string, int> combinationByDomain, string[][] combinations)
    {
        _combinationByDomain = combinationByDomain;
        _combinations = combinations;
    }

    public static BlockedDomainMap Empty { get; } = new Builder().Build();

    public int Count => _combinationByDomain.Count;

    public IEnumerable<string> Domains => _combinationByDomain.Keys;

    public static BlockedDomainMap FromCategories(IEnumerable<KeyValuePair<string, string>> categoryByDomain)
    {
        var builder = new Builder();
        foreach (var (domain, category) in categoryByDomain)
        {
            builder.Add(domain, category);
        }
        return builder.Build();
    }

    // The categories listing the domain, in the order they were added.
    public IReadOnlyList<string> GetCategories(string domain)
    {
        return _combinationByDomain.TryGetValue(domain, out var combination)
            ? _combinations[combination]
            : [];
    }

    // True when both maps block the same domains with the same categories, so no answer cached
    // by Windows can be out of date.
    public bool HasSameBlocks(BlockedDomainMap other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }
        if (Count != other.Count)
        {
            return false;
        }

        var keys = _combinations.Select(CombinationKey).ToArray();
        var otherKeys = other._combinations.Select(CombinationKey).ToArray();
        foreach (var (domain, combination) in _combinationByDomain)
        {
            if (!other._combinationByDomain.TryGetValue(domain, out var otherCombination) ||
                !string.Equals(keys[combination], otherKeys[otherCombination], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        return true;
    }

    // The domains listed by at least one of the accepted categories.
    public IEnumerable<string> DomainsIn(Func<string, bool> includesCategory)
    {
        var included = _combinations.Select(categories => categories.Any(includesCategory)).ToArray();
        return _combinationByDomain
            .Where(entry => included[entry.Value])
            .Select(entry => entry.Key);
    }

    // Looks the domains up as the DNS filter does, with the accepted categories only.
    public BlockedDomainView CreateView(Func<string, bool> includesCategory)
    {
        return new BlockedDomainView(
            _combinationByDomain,
            _combinations.Select(categories => categories.FirstOrDefault(includesCategory)).ToArray());
    }

    // Collects the domains of every source; Build hands the collected data over to the map,
    // so the builder is not used afterwards.
    public sealed class Builder
    {
        private readonly Dictionary<string, int> _combinationByDomain = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string[]> _combinations = [];
        private readonly Dictionary<string, int> _combinationIds = new(StringComparer.Ordinal);

        public void Add(string domain, string category)
        {
            if (!_combinationByDomain.TryGetValue(domain, out var current))
            {
                _combinationByDomain[domain] = Intern([category]);
                return;
            }

            var categories = _combinations[current];
            if (!categories.Contains(category, StringComparer.OrdinalIgnoreCase))
            {
                _combinationByDomain[domain] = Intern([.. categories, category]);
            }
        }

        public BlockedDomainMap Build()
        {
            return new BlockedDomainMap(_combinationByDomain, [.. _combinations]);
        }

        private int Intern(string[] categories)
        {
            var key = CombinationKey(categories);
            if (!_combinationIds.TryGetValue(key, out var id))
            {
                id = _combinations.Count;
                _combinations.Add(categories);
                _combinationIds[key] = id;
            }
            return id;
        }
    }

    private static string CombinationKey(string[] categories)
    {
        return string.Join('\u001f', categories);
    }
}

// The blocked domains as seen by one filter scope.
public sealed class BlockedDomainView
{
    private readonly IReadOnlyDictionary<string, int> _combinationByDomain;
    private readonly string?[] _categoryByCombination;

    internal BlockedDomainView(
        IReadOnlyDictionary<string, int> combinationByDomain,
        string?[] categoryByCombination)
    {
        _combinationByDomain = combinationByDomain;
        _categoryByCombination = categoryByCombination;
    }

    // A domain is blocked when it, or one of its parent domains, is listed by an accepted
    // category; the result is the first such category, in the order the map received them.
    public string? FindCategory(string domain)
    {
        var candidate = domain.Trim().TrimStart('.', '*').TrimEnd('.').ToLowerInvariant();
        while (candidate.Length > 0)
        {
            if (_combinationByDomain.TryGetValue(candidate, out var combination) &&
                _categoryByCombination[combination] is { } category)
            {
                return category;
            }

            var separator = candidate.IndexOf('.');
            if (separator < 0)
            {
                break;
            }
            candidate = candidate[(separator + 1)..];
        }
        return null;
    }
}
