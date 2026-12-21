namespace ParentalControl.Platform;

// The parentalcontrol command of the help, for a protection installed from the archive: a link
// in /usr/local/bin to the installed program. The packages of Linux bring their own in /usr/bin,
// and a file of the administrator with the same name is left alone. The link stays with the
// program when the protection is removed.
public static class CommandLink
{
    public const string Local = "/usr/local/bin/parentalcontrol";
    public const string Packaged = "/usr/bin/parentalcontrol";

    public static void Create(string installed, string link = Local, string packaged = Packaged)
    {
        if (File.Exists(packaged))
        {
            return;
        }

        var existing = new FileInfo(link);
        if (existing.LinkTarget is not null)
        {
            existing.Delete();
        }
        else if (existing.Exists || Directory.Exists(link))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        File.CreateSymbolicLink(link, installed);
    }
}
