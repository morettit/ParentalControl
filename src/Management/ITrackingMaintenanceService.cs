using ParentalControl.Tracking;

namespace ParentalControl.Management;

public interface ITrackingMaintenanceService
{
    Task<bool> IntegrityCheckAsync(CancellationToken cancellationToken = default);
    Task<string> BackupAsync(CancellationToken cancellationToken = default);
    Task<SQLiteRecoveryResult> RepairAsync(CancellationToken cancellationToken = default);
    Task ResetAsync(CancellationToken cancellationToken = default);
}
