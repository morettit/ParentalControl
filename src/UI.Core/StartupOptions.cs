namespace ParentalControl.UI;

// The command line of the interface: language, theme and the documentation screenshots.
public static class StartupOptions
{
    public static string ResolveCaptureTab(string? tab)
    {
        return tab?.ToLowerInvariant() switch
        {
            "protezione" => "protezione",
            "cronologia" => "cronologia",
            "impostazioni" => "impostazioni",
            "utenti" => "utenti",
            "manutenzione" => "manutenzione",
            _ => "dashboard"
        };
    }

    public static int ResolveCaptureTabIndex(string? tab)
    {
        return ResolveCaptureTab(tab) switch
        {
            "protezione" => (int)AppPage.Protection,
            "utenti" => (int)AppPage.Users,
            "cronologia" => (int)AppPage.History,
            "impostazioni" or "manutenzione" => (int)AppPage.Settings,
            _ => (int)AppPage.Overview
        };
    }

    // Value of a "--name value" command-line option.
    public static string? ReadOption(IReadOnlyList<string> args, string name)
    {
        for (var index = 0; index < args.Count - 1; index++)
        {
            if (args[index].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return args[index + 1];
            }
        }
        return null;
    }
}