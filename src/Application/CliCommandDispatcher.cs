namespace ParentalControl.Application;

public static class CliCommandDispatcher
{
    private static readonly HashSet<string> Commands =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "--install-service",
            "--uninstall-service",
            "--install-task",
            "--uninstall-task",
            "--block-now",
            "--unblock-now",
            "--status",
            "--integrity-check",
            "--backup-db",
            "--repair-db",
            "--reset-db",
            "--help"
        };

    public static bool TryResolve(string[] args, out string command)
    {
        if (args.Length == 0)
        {
            command = "";
            return false;
        }

        command = args[0].Trim().ToLowerInvariant();
        return Commands.Contains(command);
    }

    public static bool HasResetConfirmation(string[] args)
    {
        return args.Any(argument =>
            argument.Equals("--yes", StringComparison.OrdinalIgnoreCase));
    }
}
