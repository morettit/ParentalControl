using ParentalControl.Tracking;

namespace ParentalControl.Management;

public interface ITrackingQueryService
{
    Task<HistoryQueryResult> QueryAsync(
        HistoryFilter filter,
        int limit,
        int offset,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<string>> ReadFilterOptionsAsync(
        string column,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<TrackingRecord>> ExportAsync(
        HistoryFilter filter,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<HistoryUser>> ReadUsersAsync(
        CancellationToken cancellationToken = default);
}
