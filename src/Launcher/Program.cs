using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using ParentalControl.Launcher;

// The full release as a single executable: the interface, the CLI it runs to turn the protection
// on and their files are unpacked to the user's profile, then the interface starts from there as
// from the extracted zip, with the same arguments.
try
{
    var interfacePath = new PackageFolder(
            PackageFolder.DefaultRoot,
            new EmbeddedPackage(typeof(PackageFolder).Assembly))
        .Prepare();
    var startInfo = new ProcessStartInfo(interfacePath)
    {
        UseShellExecute = false,
        WorkingDirectory = Path.GetDirectoryName(interfacePath)
    };
    foreach (var argument in args)
    {
        startInfo.ArgumentList.Add(argument);
    }
    Process.Start(startInfo)?.Dispose();
    return 0;
}
catch (Exception exception) when (
    exception is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception)
{
    NativeMethods.ShowError(exception.Message);
    return 1;
}

namespace ParentalControl.Launcher
{
    internal static class NativeMethods
    {
        private const uint ErrorIcon = 0x10;

        // Shown in the language of Windows, among those of the interface.
        public static void ShowError(string detail)
        {
            var text = (GetUserDefaultUILanguage() & 0x3FF) switch
            {
                0x10 => $"Non è stato possibile avviare ParentalControl.\n\n{detail}\n\n" +
                        "Controlla lo spazio libero sul disco, oppure scarica il pacchetto zip, estrailo in " +
                        "una cartella e apri ParentalControl.UI.WPF.exe.",
                0x0A => $"No se pudo iniciar ParentalControl.\n\n{detail}\n\n" +
                        "Comprueba el espacio libre en el disco o descarga el paquete zip, extráelo en una " +
                        "carpeta y abre ParentalControl.UI.WPF.exe.",
                0x0C => $"Impossible de démarrer ParentalControl.\n\n{detail}\n\n" +
                        "Vérifiez l'espace libre sur le disque, ou téléchargez le paquet zip, extrayez-le " +
                        "dans un dossier et ouvrez ParentalControl.UI.WPF.exe.",
                _ => $"ParentalControl could not start.\n\n{detail}\n\n" +
                     "Check the free disk space, or download the zip package, extract it to a folder and " +
                     "open ParentalControl.UI.WPF.exe."
            };
            _ = MessageBox(IntPtr.Zero, text, "ParentalControl", ErrorIcon);
        }

        [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int MessageBox(IntPtr window, string text, string caption, uint type);

        [DllImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern ushort GetUserDefaultUILanguage();
    }
}
