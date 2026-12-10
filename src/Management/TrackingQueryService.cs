using ParentalControl.Configuration;
using ParentalControl.Tracking;

namespace ParentalControl.Management;

// Read-only access for the UI: queries never create, migrate or back up the database,
// so browsing the history cannot interfere with the running service.
public sealed class TrackingQueryService(TrackingOptions options) : ITrackingQueryService
{
    public async Task<HistoryQueryResult> QueryAsync(
        HistoryFilter filter,
        int limit,
        int offset,
        CancellationToken cancellationToken = default)
    {
        await using var store = new SQLiteTrackingStore(options);
        return await store.OpenReadOnlyAsync(cancellationToken)
            ? await store.QueryAttemptsAsync(filter, limit, offset, cancellationToken)
            : HistoryQueryResult.Empty;
    }

    public async Task<IReadOnlyCollection<string>> ReadFilterOptionsAsync(
        string column,
        CancellationToken cancellationToken = default)
    {
        await using var store = new SQLiteTrackingStore(options);
        return await store.OpenReadOnlyAsync(cancellationToken)
            ? await store.ReadFilterOptionsAsync(column, cancellationToken)
            : Array.Empty<string>();
    }

    public async Task<IReadOnlyCollection<TrackingRecord>> ExportAsync(
        HistoryFilter filter,
        CancellationToken cancellationToken = default)
    {
        await using var store = new SQLiteTrackingStore(options);
        return await store.OpenReadOnlyAsync(cancellationToken)
            ? await store.ExportAttemptsAsync(filter, cancellationToken)
            : Array.Empty<TrackingRecord>();
    }

    public async Task<IReadOnlyCollection<HistoryUser>> ReadUsersAsync(
        CancellationToken cancellationToken = default)
    {
        await using var store = new SQLiteTrackingStore(options);
        return await store.OpenReadOnlyAsync(cancellationToken)
            ? await store.ReadUsersAsync(cancellationToken)
            : Array.Empty<HistoryUser>();
    }
}
