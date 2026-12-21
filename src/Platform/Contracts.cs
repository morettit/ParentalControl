using ParentalControl.Configuration;
using ParentalControl.Management;

namespace ParentalControl.Platform;

// Forgets the DNS answers given before a change of blocks or of the user at the computer.
public interface IDnsCacheFlusher
{
    Task FlushAsync();
}

// Sends the DNS queries of the computer to the local filter, and undoes it: on Windows the network
// adapters ask 127.0.0.1, with firewall rules for the filter; on Linux a table of nftables
// redirects the queries; on macOS every network service gets 127.0.0.1 as its server.
public interface ISystemDnsRedirect
{
    Task ApplyAsync(TrackingOptions tracking, CancellationToken cancellationToken = default);

    Task RemoveAsync(CancellationToken cancellationToken = default);
}

// Starts the protection with the computer: a Windows service or startup task, a systemd unit, a
// launchd daemon. Registering does not start it, so that the DNS can be redirected in between,
// as the installation of Windows has always done.
public interface IServiceRegistrar
{
    Task<ProtectionInstallation> GetInstallationAsync(CancellationToken cancellationToken = default);

    Task RegisterAsync(string executable, CancellationToken cancellationToken = default);

    Task StartAsync(CancellationToken cancellationToken = default);

    // Stops the protection and removes it from the startup of the computer.
    Task UninstallAsync(CancellationToken cancellationToken = default);
}

// Turns off the secure DNS of the browsers for the filtered accounts and reports where it is in
// force, for status.json. Asynchronous because macOS changes the policies with system tools.
public interface IBrowserPolicyEnforcer
{
    Task<BrowserPolicyStatus> RefreshAsync(
        UserFilterOptions users,
        IEnumerable<string?> signedInSids,
        CancellationToken cancellationToken = default);

    // Undoes every change, for example when the protection is removed.
    Task<BrowserPolicyCleanup> RemoveAllAsync(CancellationToken cancellationToken = default);
}

// How the undo went: the accounts whose browsers had their policies removed, and those whose
// policies could not be removed.
public sealed record BrowserPolicyCleanup(int Cleaned, IReadOnlyList<string> Failed);