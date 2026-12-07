namespace ParentalControl.Management;

public interface ITaskSchedulerService
{
    Task<bool> IsInstalledAsync(CancellationToken cancellationToken = default);
    Task<bool> InstallAsync(CancellationToken cancellationToken = default);
    Task<bool> RemoveAsync(CancellationToken cancellationToken = default);
}
