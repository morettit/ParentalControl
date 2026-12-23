namespace ParentalControl.Management;

public enum ProtectionInstallation
{
    None,
    Task,
    Service
}

// Installing and removing the protection go through the CLI with the rights of an administrator:
// AuthenticationCancelledException when the administrator does not authorize it,
// CliCommandException when the CLI fails.
public interface ITaskSchedulerService
{
    Task<ProtectionInstallation> GetInstallationAsync(CancellationToken cancellationToken = default);
    Task InstallAsync(CancellationToken cancellationToken = default);
    Task RemoveAsync(CancellationToken cancellationToken = default);
}
