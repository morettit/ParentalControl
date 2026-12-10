namespace ParentalControl.Management;

public enum ProtectionInstallation
{
    None,
    Task,
    Service
}

public interface ITaskSchedulerService
{
    Task<ProtectionInstallation> GetInstallationAsync(CancellationToken cancellationToken = default);
    Task<bool> InstallAsync(CancellationToken cancellationToken = default);
    Task<bool> RemoveAsync(CancellationToken cancellationToken = default);
}
