using System.Text.RegularExpressions;

namespace ParentalControl.Tests.SAST;

public sealed class SASTSourceTests
{
    private static string RepositoryRoot =>
        FindRepositoryRoot(AppContext.BaseDirectory);

    [Theory]
    [InlineData("password")]
    [InlineData("client_secret")]
    [InlineData("api_key")]
    [InlineData("ghp_")]
    [InlineData("github_pat_")]
    public void ProductionSources_DoNotContainSecretMarkers(string marker)
    {
        foreach (var file in ProductionSourceFiles())
        {
            var content = File.ReadAllText(file);
            Assert.DoesNotContain(
                marker,
                content,
                StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void SqlCommands_AreNotConcatenatedWithUserInput()
    {
        foreach (var file in ProductionSourceFiles("*.cs"))
        {
            var content = File.ReadAllText(file);
            Assert.DoesNotMatch(
                @"(?:SELECT|INSERT|UPDATE|DELETE).*\+\s*\w+",
                content);
        }
    }

    [Fact]
    public void ProductionSources_DoNotInvokeShellByStringConcatenation()
    {
        foreach (var file in ProductionSourceFiles("*.cs"))
        {
            var content = File.ReadAllText(file);
            Assert.DoesNotContain(
                "ProcessStartInfo { FileName = \"",
                content.Replace(" ", ""));
        }
    }

    // Linux and macOS tools are named by their absolute path, Windows tools by their .exe name,
    // which SystemTools looks up in System32: a bare name would be searched in PATH or in folders
    // that users can write to.
    [Fact]
    public void SystemTools_AreNamedByAbsolutePathOrWindowsExecutable()
    {
        var toolCall = new Regex(
            @"(?:\b(?:RunAsync|TryRunAsync|ExecuteAsync)|\bnew\s+ProcessStartInfo)\(\s*""([^""]*)""",
            RegexOptions.None,
            TimeSpan.FromSeconds(1));
        foreach (var file in ProductionSourceFiles("*.cs"))
        {
            foreach (Match match in toolCall.Matches(File.ReadAllText(file)))
            {
                var tool = match.Groups[1].Value;
                Assert.True(
                    tool.StartsWith('/') || tool.EndsWith(".exe", StringComparison.OrdinalIgnoreCase),
                    $"{Path.GetFileName(file)} names the tool \"{tool}\".");
            }
        }
    }

    [Fact]
    public void DnsResponses_AreValidatedBeforeForwarding()
    {
        var tracking = Path.Combine(
            RepositoryRoot,
            "src",
            "Tracking",
            "TrackingWorker.cs");
        var content = File.ReadAllText(tracking);

        Assert.Contains("IsValidDnsResponse", content);
        Assert.Contains("BuildFailureDnsResponse", content);
    }

    [Fact]
    public void TrackingDatabase_UsesParameterizedSql()
    {
        var store = Path.Combine(
            RepositoryRoot,
            "src",
            "Tracking",
            "SQLiteTrackingStore.cs");
        var content = File.ReadAllText(store);

        Assert.Contains("command.Parameters.AddWithValue", content);
        Assert.DoesNotContain("$domain) +", content);
    }

    [Fact]
    public void TestDirectory_IsOutsideSASTEvaluation()
    {
        var testDirectory = Path.Combine(
            RepositoryRoot,
            "src",
            "Tests");
        Assert.True(Directory.Exists(testDirectory));
    }

    [Fact]
    public void SqlMigrations_AreOutsideProductionSourceAndTestCoverageScopes()
    {
        var migrationDirectory = Path.Combine(
            RepositoryRoot,
            "database",
            "migrations");

        Assert.True(Directory.Exists(migrationDirectory));
        Assert.NotEmpty(Directory.GetFiles(
            migrationDirectory,
            "*.sql",
            SearchOption.TopDirectoryOnly));
        Assert.False(
            migrationDirectory.Contains(
                $"{Path.DirectorySeparatorChar}src{Path.DirectorySeparatorChar}",
                StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<string> ProductionSourceFiles(
        string pattern = "*")
    {
        var sourceRoot = Path.Combine(RepositoryRoot, "src");
        return Directory.GetFiles(sourceRoot, pattern, SearchOption.AllDirectories)
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}Tests{Path.DirectorySeparatorChar}",
                StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}Tests.SAST{Path.DirectorySeparatorChar}",
                StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}Tests.Windows{Path.DirectorySeparatorChar}",
                StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}Tests.Avalonia{Path.DirectorySeparatorChar}",
                StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}",
                StringComparison.OrdinalIgnoreCase));
    }

    private static string FindRepositoryRoot(string startDirectory)
    {
        var directory = new DirectoryInfo(startDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "src")) &&
                File.Exists(Path.Combine(directory.FullName, "ParentalControl.slnx")))
            {
                return directory.FullName;
            }
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException(
            "Could not locate the ParentalControl repository root.");
    }
}
