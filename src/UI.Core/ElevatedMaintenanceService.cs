using ParentalControl.Management;
using ParentalControl.Tracking;

namespace ParentalControl.UI;

// Linux and macOS: the history belongs to root, so its maintenance goes through the CLI next to
// the interface, which an administrator authorizes and which stops the protection while it
// repairs or empties the database. The CLI reads the same settings as the interface.
public sealed class ElevatedMaintenanceService(IElevatedCli cli) : ITrackingMaintenanceService
{
    // What --integrity-check prints for a damaged database, exiting with 1.
    private const string DamagedDatabase = "Database integrity: INVALID";

    public async Task<bool> IntegrityCheckAsync(CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(["--integrity-check"], cancellationToken, acceptDamage: true);
        return result.ExitCode == 0;
    }

    public async Task<string> BackupAsync(CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(["--backup-db"], cancellationToken);
        return result.StandardOutput.Trim();
    }

    public async Task<SQLiteRecoveryResult> RepairAsync(CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(["--repair-db"], cancellationToken);
        var line = result.StandardOutput.Trim();
        return Enum.GetValues<SQLiteRecoveryResult>()
            .Where(outcome => TrackingMaintenanceService.DescribeRepair(outcome) == line)
            .DefaultIfEmpty(SQLiteRecoveryResult.Repaired)
            .First();
    }

    public async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        await RunAsync(["--reset-db", "--yes"], cancellationToken);
    }

    // A failure carries what the CLI wrote, shown on request next to a message of the interface.
    private async Task<CommandResult> RunAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken,
        bool acceptDamage = false)
    {
        var result = await cli.RunAsync(arguments, cancellationToken)
                     ?? throw new AuthenticationCancelledException();
        if (result.ExitCode == 0 ||
            (acceptDamage && result.StandardOutput.Contains(DamagedDatabase, StringComparison.Ordinal)))
        {
            return result;
        }

        throw CliCommandException.From(string.Join(' ', arguments), result);
    }
}
