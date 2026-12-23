using System.Text.RegularExpressions;

namespace ParentalControl.Tests;

// The READMEs and the guides link the files of the latest release directly, so their links name one
// version: that of the newest notes in .github/release-notes, which a release adds before its tag.
public sealed class ReleaseDocumentationTests
{
    private static readonly Regex DownloadLink = new(
        @"https://github\.com/morettit/ParentalControl/releases/download/(?<tag>v\d+\.\d+\.\d+)/(?<file>[^\s)""'`<>]+)",
        RegexOptions.None,
        TimeSpan.FromSeconds(1));

    // An image of the repository, in Markdown or in HTML.
    private static readonly Regex LocalImage = new(
        @"!\[[^\]]*\]\((?<path>(?!https?://)[^)\s]+)\)|<img\s[^>]*src=""(?<path>(?!https?://)[^""]+)""",
        RegexOptions.None,
        TimeSpan.FromSeconds(1));

    [Fact]
    public void Documentation_LinksTheFilesOfTheNewestRelease()
    {
        var root = RepositoryRoot();
        var newest = ReleaseNotes(root).Select(Path.GetFileNameWithoutExtension)
            .OrderBy(tag => Version.Parse(tag![1..]))
            .Last();
        var documents = Directory.GetFiles(root, "README*.md")
            .Concat(Directory.GetFiles(Path.Combine(root, "docs"), "*.md"));

        var links = 0;
        foreach (var document in documents)
        {
            foreach (Match link in DownloadLink.Matches(File.ReadAllText(document)))
            {
                links++;
                Assert.True(
                    link.Groups["tag"].Value == newest,
                    $"{Path.GetFileName(document)} links {link.Value}: with the notes of {newest}, the links move to the files of {newest}.");
                AssertBelongsToItsRelease(link);
            }
        }
        Assert.True(links > 0, "The documentation links no file of a release.");
    }

    [Fact]
    public void ReleaseNotes_LinkTheFilesOfTheirOwnRelease()
    {
        foreach (var notes in ReleaseNotes(RepositoryRoot()))
        {
            var tag = Path.GetFileNameWithoutExtension(notes);
            foreach (Match link in DownloadLink.Matches(File.ReadAllText(notes)))
            {
                Assert.Equal(tag, link.Groups["tag"].Value);
                AssertBelongsToItsRelease(link);
            }
        }
    }

    // The badges of the platforms and of the supported systems are files of docs/badges, like the
    // screenshots: each README shows the same ones, and each exists.
    [Fact]
    public void Readmes_ShowTheSameImagesOfTheRepository()
    {
        var root = RepositoryRoot();
        var shown = Directory.GetFiles(root, "README*.md").ToDictionary(
            readme => Path.GetFileName(readme),
            readme => LocalImage.Matches(File.ReadAllText(readme))
                .Select(image => image.Groups["path"].Value)
                .ToHashSet());

        var italian = shown["README.md"];
        Assert.NotEmpty(italian);
        foreach (var (readme, images) in shown)
        {
            foreach (var image in images)
            {
                Assert.True(File.Exists(Path.Combine(root, image)), $"{readme} shows {image}, which does not exist.");
            }
            Assert.True(
                images.SetEquals(italian),
                $"{readme} differs from README.md: it lacks [{string.Join(", ", italian.Except(images))}] and adds [{string.Join(", ", images.Except(italian))}].");
        }
    }

    // Archives, executables and SHA256SUMS carry the tag, such as v2.1.0; packages the version and
    // the package revision, such as 2.1.0-1.
    private static void AssertBelongsToItsRelease(Match link)
    {
        var tag = link.Groups["tag"].Value;
        var file = link.Groups["file"].Value;
        Assert.True(
            file.Contains($"-{tag}") || file.Contains($"{tag[1..]}-1"),
            $"{file} is not a file of {tag}.");
    }

    private static string[] ReleaseNotes(string root) =>
        Directory.GetFiles(Path.Combine(root, ".github", "release-notes"), "v*.md");

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ParentalControl.slnx")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new DirectoryNotFoundException("The repository was not found.");
    }
}
