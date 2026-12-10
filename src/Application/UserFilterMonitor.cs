using System.ComponentModel;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ParentalControl.Configuration;
using ParentalControl.Tracking;
using ParentalControl.Windows;

namespace ParentalControl.Application;

// Follows who is signed in and tells the DNS filter which blocks apply. When the blocks change,
// the Windows DNS cache is cleared: answers cached for the previous user would otherwise keep
// blocking, or keep allowing, the sites of the other categories for a while.
public sealed class UserFilterMonitor(
    ILogger<UserFilterMonitor> logger,
    IOptionsMonitor<ProtectionOptions> settings,
    TrackingWorker tracking,
    IUserSessionSource sessions,
    Func<Task>? flushDnsCache = null) : BackgroundService
{
    private readonly Func<Task> _flushDnsCache =
        flushDnsCache ?? (() => ProcessRunner.RunAsync("ipconfig", "/flushdns"));

    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            do
            {
                await RefreshAsync();
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The protection is stopping.
        }
    }

    public async Task RefreshAsync()
    {
        var scope = UserFilterPolicy.Decide(settings.CurrentValue.Users, ReadSessions());
        var previous = tracking.Scope;
        if (scope.HasSameRules(previous) && scope.HasSameUser(previous))
        {
            return;
        }

        tracking.SetScope(scope);
        if (scope.HasSameRules(previous))
        {
            return;
        }

        logger.LogInformation(
            "Blocks for the signed-in users: {Blocks}.",
            scope.IsComplete ? "all categories" : "categories for everyone only");
        try
        {
            await _flushDnsCache();
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            logger.LogWarning(ex, "Could not clear the DNS cache after the blocks changed.");
        }
    }

    // Without the list of sessions nobody can be recognised as exempt, so every block applies.
    private IReadOnlyList<UserSession> ReadSessions()
    {
        try
        {
            return sessions.GetSessions();
        }
        catch (Win32Exception ex)
        {
            logger.LogWarning(ex, "Could not read the signed-in users.");
            return [];
        }
    }
}
