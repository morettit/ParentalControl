using System.Reflection;

namespace ParentalControl.Launcher;

// The full package that the release embeds in the launcher, as resources named "Package/"
// followed by the path of each file.
public sealed class EmbeddedPackage : IPackageContent
{
    private const string Prefix = "Package/";

    private readonly Assembly _assembly;
    private readonly Dictionary<string, string> _resources;

    public EmbeddedPackage(Assembly assembly)
    {
        _assembly = assembly;
        // The build gives every different content a different module version id.
        Id = assembly.ManifestModule.ModuleVersionId.ToString("N");
        // MSBuild separates the folders in the name of a resource with backslashes.
        _resources = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal))
            .ToDictionary(
                name => name[Prefix.Length..].Replace('\\', '/'),
                name => name,
                StringComparer.OrdinalIgnoreCase);
    }

    public string Id { get; }

    public IReadOnlyCollection<string> Files => _resources.Keys;

    public Stream Open(string file)
    {
        return _assembly.GetManifestResourceStream(_resources[file])
               ?? throw new InvalidDataException($"The package file {file} is missing.");
    }
}
