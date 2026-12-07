using ParentalControl.Tracking;

namespace ParentalControl.Management;

public interface ITrackingQueryService
{
    Task<IReadOnlyCollection<TrackingRecord>> ReadRecentAsync(
        int days,
        CancellationToken cancellationToken = default);
}
