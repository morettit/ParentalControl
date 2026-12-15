namespace ParentalControl.Launcher;

// The files of the full release that the launcher carries.
public interface IPackageContent
{
    // Different for every build, so that each one unpacks to a folder of its own.
    string Id { get; }

    // Paths relative to the package folder, with '/' between folders.
    IReadOnlyCollection<string> Files { get; }

    // The content of a file, in a stream whose length is known.
    Stream Open(string file);
}

// Unpacks the full release into the user's profile, where the interface runs next to the CLI it
// starts to turn the protection on, as from the extracted zip.
public sealed class PackageFolder(string root, IPackageContent content)
{
    public const string InterfaceFile = "ParentalControl.UI.WPF.exe";

    // Edited from the interface until the protection is installed, which then copies them:
    // unpacking again never replaces the settings.
    private const string SettingsFile = "appsettings.json";

    private readonly string _root = Path.GetFullPath(root);

    public static string DefaultRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ParentalControl",
        "Package");

    // Unpacks the files that are missing or different and returns the path of the interface.
    public string Prepare()
    {
        if (!content.Files.Contains(InterfaceFile, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("This executable does not carry the ParentalControl interface.");
        }

        var folder = Path.Combine(_root, content.Id);
        foreach (var file in content.Files)
        {
            Unpack(file, folder);
        }
        RemoveOtherBuilds(folder);
        return Path.Combine(folder, InterfaceFile);
    }

    private void Unpack(string file, string folder)
    {
        var target = Path.GetFullPath(Path.Combine(folder, file));
        if (!target.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"The package file {file} lies outside the package folder.");
        }

        if (File.Exists(target) &&
            (string.Equals(file, SettingsFile, StringComparison.OrdinalIgnoreCase) || HasPackageContent(file, target)))
        {
            return;
        }

        // Written aside and then renamed, so that an interrupted start never leaves half a file.
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var partial = target + ".partial";
        using (var source = content.Open(file))
        using (var output = File.Create(partial))
        {
            source.CopyTo(output);
        }
        File.Move(partial, target, overwrite: true);
    }

    // The folder belongs to the account that started the launcher, and the interface runs the CLI
    // from it as administrator: a file changed there, even keeping its size, is written again.
    private bool HasPackageContent(string file, string target)
    {
        using var expected = content.Open(file);
        using var actual = File.OpenRead(target);
        if (expected.Length != actual.Length)
        {
            return false;
        }

        var left = new byte[81920];
        var right = new byte[left.Length];
        int read;
        while ((read = expected.ReadAtLeast(left, left.Length, throwOnEndOfStream: false)) > 0)
        {
            if (actual.ReadAtLeast(right.AsSpan(0, read), read, throwOnEndOfStream: false) != read ||
                !left.AsSpan(0, read).SequenceEqual(right.AsSpan(0, read)))
            {
                return false;
            }
        }
        return true;
    }

    // The folders of older builds are removed, except one whose interface is still open, which
    // a later start removes.
    private void RemoveOtherBuilds(string current)
    {
        foreach (var folder in Directory.GetDirectories(_root))
        {
            if (string.Equals(folder, current, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                // A running interface cannot be deleted: its folder then stays whole.
                File.Delete(Path.Combine(folder, InterfaceFile));
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Still in use: a later start removes it.
            }
        }
    }
}
