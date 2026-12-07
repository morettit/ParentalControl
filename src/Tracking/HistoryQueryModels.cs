namespace ParentalControl.Tracking;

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
    IReadOnlyCollection<HistoryAggregate> TopDomains);
