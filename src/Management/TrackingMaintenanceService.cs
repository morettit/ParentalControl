using ParentalControl.Configuration;
using ParentalControl.Tracking;

namespace ParentalControl.Management;

public sealed class TrackingMaintenanceService : ITrackingMaintenanceService
{
    private readonly SQLiteRecoveryService _recovery;

    public TrackingMaintenanceService(TrackingOptions options)
    {
        _recovery = new SQLiteRecoveryService(options);
    }

    public Task<bool> IntegrityCheckAsync(
        CancellationToken cancellationToken = default)
    {
        return _recovery.IntegrityCheckAsync(cancellationToken);
    }

    public Task<string> BackupAsync(
        CancellationToken cancellationToken = default)
    {
        return _recovery.BackupAsync(cancellationToken);
    }

    public Task<SQLiteRecoveryResult> RepairAsync(
        CancellationToken cancellationToken = default)
    {
        return _recovery.RepairAsync(cancellationToken);
    }

    public Task ResetAsync(
        CancellationToken cancellationToken = default)
    {
        return _recovery.ResetAsync(cancellationToken);
    }
}
