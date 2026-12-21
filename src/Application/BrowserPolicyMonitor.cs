using System.ComponentModel;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ParentalControl.Configuration;
using ParentalControl.Management;
using ParentalControl.Platform;

namespace ParentalControl.Application;

// Applies the browser policies when the filtered accounts sign in, checks them again every few
// seconds and reports in status.json where they are in force. The profile of an account is
// loaded only while the account is signed in, so that is when its policies can be changed.
public sealed class BrowserPolicyMonitor(
    ILogger<BrowserPolicyMonitor> logger,
    IOptionsMonitor<ProtectionOptions> settings,
    IUserSessionSource sessions,
    IBrowserPolicyEnforcer manager,
    ServiceStatusFile? statusFile = null) : BackgroundService
{
    private BrowserPolicyStatus? _published;
    private bool _readFailing;
    private bool _writeFailing;

    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            do
            {
                await RefreshAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The protection is stopping.
        }
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        BrowserPolicyStatus status;
        try
        {
            status = await manager.RefreshAsync(
                settings.CurrentValue.Users,
                ReadSessions().Select(session => session.UserSid),
                cancellationToken);
            _readFailing = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The record of the changes cannot be read: nothing is changed until it can.
            if (!_readFailing)
            {
                _readFailing = true;
                logger.LogWarning(ex, "Could not read what the browser policies changed.");
            }
            return;
        }

        if (statusFile is null || (_published is not null && _published.HasSameContent(status)))
        {
            return;
        }

        // Published again at the next check until the file can be written.
        try
        {
            statusFile.Update(current => current with { BrowserPolicies = status });
            _published = status;
            _writeFailing = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!_writeFailing)
            {
                _writeFailing = true;
                logger.LogWarning(ex, "Could not write the service status file.");
            }
        }
    }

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
