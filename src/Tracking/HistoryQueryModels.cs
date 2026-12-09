namespace ParentalControl.Tracking;

public sealed record HistoryFilter(
    DateTimeOffset SinceUtc,
    DateTimeOffset UntilUtc,
    string? Domain = null,
    string? Category = null,
    string? Source = null,
    bool? Blocked = null);

public sealed record HistorySummary(
    int Total,
    int Blocked,
    int Allowed,
    int DistinctDomains);

public sealed record HistoryAggregate(
    string Name,
    int Count);

public sealed record HistoryQueryResult(
    HistorySummary Summary,
    IReadOnlyCollection<TrackingRecord> Records,
    IReadOnlyCollection<HistoryAggregate> TopCategories,
    IReadOnlyCollection<HistoryAggregate> TopDomains)
{
    public static HistoryQueryResult Empty { get; } = new(
        new HistorySummary(0, 0, 0, 0),
        [],
        [],
        []);
}
