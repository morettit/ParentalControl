using System.IO;

namespace ParentalControl.UI.WPF;

// The settings shipped with this version, built into the interface: next to an installed
// interface the settings file is the one in use, which an older version may have written.
public static class ShippedSettings
{
    public const string ResourceName = "ParentalControl.UI.WPF.appsettings.json";

    public static Stream? Open()
    {
        return typeof(ShippedSettings).Assembly.GetManifestResourceStream(ResourceName);
    }
}
