using System.ComponentModel;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ParentalControl.Configuration;
using ParentalControl.Platform;

namespace ParentalControl.Application;

// Sends the DNS of the computer to the filter when the protection starts, and again when the port
// of the filter changes: on Linux the table of nftables does not survive a restart. The redirect
// stays when the protection stops: without the filter no name is resolved, as on Windows, which
// blocks too much rather than too little. A redirect that fails is tried again.
public sealed class DnsRedirectWorker(
    ILogger<DnsRedirectWorker> logger,
    IOptionsMonitor<ProtectionOptions> settings,
    ISystemDnsRedirect redirect) : BackgroundService
{
    public TimeSpan RetryInterval { get; init; } = TimeSpan.FromSeconds(30);

    // Raised after each attempt with its outcome; the tests wait for it.
    public event EventHandler<bool>? Attempted;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var changed = new SemaphoreSlim(0);
        using var subscription = settings.OnChange((_, _) => changed.Release());
        int? appliedPort = null;
        try
        {
            while (true)
            {
                var tracking = settings.CurrentValue.Tracking;
                if (appliedPort != tracking.DnsPort)
                {
                    appliedPort = await ApplyAsync(tracking, stoppingToken) ? tracking.DnsPort : null;
                }

                var retry = appliedPort is null
                    ? Task.Delay(RetryInterval, stoppingToken)
                    : Task.Delay(Timeout.Infinite, stoppingToken);
                await Task.WhenAny(changed.WaitAsync(stoppingToken), retry);
                stoppingToken.ThrowIfCancellationRequested();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The protection is stopping: the redirect stays.
        }
    }

    private async Task<bool> ApplyAsync(TrackingOptions tracking, CancellationToken cancellationToken)
    {
        bool applied;
        try
        {
            await redirect.ApplyAsync(tracking, cancellationToken);
            logger.LogInformation("DNS of the computer sent to the filter on port {Port}.", tracking.DnsPort);
            applied = true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception)
        {
            logger.LogError(ex, "Could not send the DNS of the computer to the filter: trying again in {Interval}.", RetryInterval);
            applied = false;
        }
        Attempted?.Invoke(this, applied);
        return applied;
    }
}
