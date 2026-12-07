using System.Text.RegularExpressions;
using NUnit.Framework;

namespace CompanyName.MyMeetings.ArchTests.Build
{
    /// <summary>
    /// CI runs integration tests only through the NUKE RunAllIntegrationTests target, which lists one target per
    /// test project. A project missing from that list is never run: the Registrations tests once were.
    /// </summary>
    [TestFixture]
    public class IntegrationTestTargetsTests
    {
        [Test]
        public void EveryIntegrationTestProject_IsRunByRunAllIntegrationTests()
        {
            var repositoryRoot = FindRepositoryRoot();
            var buildSource = File.ReadAllText(Path.Combine(repositoryRoot, "build", "BuildIntegrationTests.cs"));
            var runAllDependencies = GetRunAllIntegrationTestsDependencies(buildSource);

            var projects = Directory
                .GetFiles(Path.Combine(repositoryRoot, "src"), "*.IntegrationTests.csproj", SearchOption.AllDirectories)
                .Where(ContainsTests)
                .Select(Path.GetFileNameWithoutExtension)
                .ToList();

            Assert.That(projects, Has.Count.EqualTo(6), "integration test projects found");
            Assert.That(
                projects.Where(project => !GetRunTargetsFor(buildSource, project).Any(runAllDependencies.Contains)),
                Is.Empty,
                "integration test projects that RunAllIntegrationTests does not run");
        }

        private static bool ContainsTests(string projectPath)
        {
            return Directory
                .GetFiles(Path.GetDirectoryName(projectPath)!, "*.cs", SearchOption.AllDirectories)
                .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                .Any(path => File.ReadAllText(path).Contains("[Test]", StringComparison.Ordinal));
        }

        private static HashSet<string> GetRunAllIntegrationTestsDependencies(string buildSource)
        {
            var match = Regex.Match(buildSource, @"Target RunAllIntegrationTests\s*=>\s*_\s*=>\s*_\s*\.DependsOn\(([^)]*)\)");
            Assert.That(match.Success, "RunAllIntegrationTests with a DependsOn list");

            return match.Groups[1].Value
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.Ordinal);
        }

        private static IEnumerable<string> GetRunTargetsFor(string buildSource, string projectName)
        {
            var constants = Regex
                .Matches(buildSource, @"const string (\w+)\s*=\s*""" + Regex.Escape(projectName) + @""";")
                .Select(match => match.Groups[1].Value)
                .ToList();

            // Each target runs from its declaration to the next one.
            var targets = Regex.Split(buildSource, @"(?=\bTarget \w+\s*=>)");
            return targets
                .Select(target => (Name: Regex.Match(target, @"^Target (\w+)").Groups[1].Value, Body: target))
                .Where(target => target.Name.StartsWith("Run", StringComparison.Ordinal) &&
                                 target.Body.Contains("DotNetTest(", StringComparison.Ordinal) &&
                                 constants.Any(constant => target.Body.Contains($"GetAllProjects({constant})", StringComparison.Ordinal)))
                .Select(target => target.Name);
        }

        private static string FindRepositoryRoot()
        {
            for (var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); directory != null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "build", "BuildIntegrationTests.cs")))
                {
                    return directory.FullName;
                }
            }

            throw new DirectoryNotFoundException("Could not find the repository root above the test directory.");
        }
    }
}
