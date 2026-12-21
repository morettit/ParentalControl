using ParentalControl.Tracking;

namespace ParentalControl.Blocklists;

// The lists of the enabled categories of new settings, kept in memory while the protection
// applies them, so that each one downloads at most once. It starts from the copies of the last
// downloads (BlocklistComposer.ReadCopiesAsync).
public sealed class BlocklistSet
{
    // The sources of a category or two at a time: few enough to keep the memory of the service
    // small while the lists are parsed.
    private const int ParallelDownloads = 4;

    private readonly BlocklistComposer _composer;
    private readonly string[] _configured;
    private readonly IReadOnlyList<ListSource> _sources;
    private readonly string[][] _lists;
    private readonly bool[] _hadCopy;

    internal BlocklistSet(
        BlocklistComposer composer,
        string[] configured,
        IReadOnlyList<ListSource> sources,
        string[][] lists)
    {
        _composer = composer;
        _configured = configured;
        _sources = sources;
        _lists = lists;
        _hadCopy = [.. lists.Select(list => list.Length > 0)];
        Blocks = Build();
    }

    // The blocks of the configured domains and of the lists available so far.
    public BlockedDomainMap Blocks { get; private set; }

    // True when a list has never been downloaded, as for a category just enabled.
    public bool HasMissingLists => _hadCopy.Contains(false);

    // Downloads the lists without a copy side by side and reports the blocks each time one of
    // them arrives: a slow source holds back none of the others.
    public async Task DownloadMissingAsync(
        Func<BlockedDomainMap, Task> arrived,
        CancellationToken cancellationToken)
    {
        using var gate = new SemaphoreSlim(1, 1);
        var missing = Enumerable.Range(0, _sources.Count).Where(index => !_hadCopy[index]);
        await Parallel.ForEachAsync(
            missing,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = ParallelDownloads,
                CancellationToken = cancellationToken
            },
            async (index, token) =>
            {
                var domains = await _composer.DownloadAsync(_sources[index], token);
                if (domains.Count == 0)
                {
                    return;
                }

                await gate.WaitAsync(token);
                try
                {
                    _lists[index] = ToArray(domains);
                    Blocks = Build();
                    await arrived(Blocks);
                }
                finally
                {
                    gate.Release();
                }
            });
    }

    // Downloads again, one after the other, the lists that had a copy; the lists downloaded by
    // DownloadMissingAsync are not downloaded twice. A list that cannot be downloaded keeps
    // its copy.
    public async Task DownloadCopiesAgainAsync(CancellationToken cancellationToken)
    {
        var changed = false;
        foreach (var index in Enumerable.Range(0, _sources.Count).Where(index => _hadCopy[index]))
        {
            var domains = await _composer.DownloadAsync(_sources[index], cancellationToken);
            if (domains.Count > 0)
            {
                _lists[index] = ToArray(domains);
                changed = true;
            }
        }

        if (changed)
        {
            Blocks = Build();
        }
    }

    // Only the domains stay in memory, not the set used to remove the duplicates.
    internal static string[] ToArray(IReadOnlyCollection<string> domains)
    {
        return domains as string[] ?? [.. domains];
    }

    // Always in the order of the settings, whatever the order the lists arrived in.
    private BlockedDomainMap Build()
    {
        var blocked = new BlockedDomainMap.Builder();
        foreach (var domain in _configured)
        {
            blocked.Add(domain, BlocklistComposer.ConfiguredCategory);
        }

        for (var index = 0; index < _sources.Count; index++)
        {
            foreach (var domain in _lists[index])
            {
                blocked.Add(domain, _sources[index].Category);
            }
        }
        return blocked.Build();
    }
}
