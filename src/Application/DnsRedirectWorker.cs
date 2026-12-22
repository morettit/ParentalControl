using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ParentalControl.Configuration;
using ParentalControl.Platform;

namespace ParentalControl.Application;

// Sends the DNS of the computer to the filter when the protection starts, and again when the port
// of the filter changes: on Linux the table of nftables does not survive a restart. On macOS a
// new network service starts with the DNS of DHCP, so the redirect is applied again every
// RecheckInterval, quietly when nothing changed. The redirect stays when the protection stops:
// without the filter no name is resolved, as on Windows, which blocks too much rather than too
// little. A redirect that fails is tried again.
public sealed class DnsRedirectWorker(
    ILogger<DnsRedirectWorker> logger,
    IOptionsMonitor<ProtectionOptions> settings,
    ISystemDnsRedirect redirect) : BackgroundService
{
    public TimeSpan RetryInterval { get; init; } = TimeSpan.FromSeconds(30);

    public TimeSpan RecheckInterval { get; init; } = Timeout.InfiniteTimeSpan;

    // Raised after each attempt with its outcome; the tests wait for it.
    public event EventHandler<bool>? Attempted;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var changed = new SemaphoreSlim(0);
        using var subscription = settings.OnChange((_, _) => changed.Release());
        int? appliedPort = null;
        var recheck = false;
        // One wait at a time: a wait left behind by a timer would take the next change.
        Task? waitingForChange = null;
        // A change of the other settings does not put the next attempt off.
        var sinceAttempt = Stopwatch.StartNew();
        try
        {
            while (true)
            {
                var tracking = settings.CurrentValue.Tracking;
                if (appliedPort != tracking.DnsPort || recheck)
                {
                    var announce = appliedPort != tracking.DnsPort;
                    appliedPort = await ApplyAsync(tracking, announce, stoppingToken) ? tracking.DnsPort : null;
                    sinceAttempt.Restart();
                }

                waitingForChange ??= changed.WaitAsync(stoppingToken);
                using var timer = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                var interval = appliedPort is null ? RetryInterval : RecheckInterval;
                var elapsed = Task.Delay(Remaining(interval, sinceAttempt.Elapsed), timer.Token);
                var woken = await Task.WhenAny(waitingForChange, elapsed);
                await timer.CancelAsync();
                stoppingToken.ThrowIfCancellationRequested();
                recheck = woken == elapsed;
                if (!recheck)
                {
                    waitingForChange = null;
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The protection is stopping: the redirect stays.
        }
    }

    private static TimeSpan Remaining(TimeSpan interval, TimeSpan elapsed)
    {
        if (interval == Timeout.InfiniteTimeSpan)
        {
            return interval;
        }
        return interval > elapsed ? interval - elapsed : TimeSpan.Zero;
    }

    private async Task<bool> ApplyAsync(TrackingOptions tracking, bool announce, CancellationToken cancellationToken)
    {
        bool applied;
        try
        {
            await redirect.ApplyAsync(tracking, cancellationToken);
            if (announce)
            {
                logger.LogInformation("DNS of the computer sent to the filter on port {Port}.", tracking.DnsPort);
            }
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
