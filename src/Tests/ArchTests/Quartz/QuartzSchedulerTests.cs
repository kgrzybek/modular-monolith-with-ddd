using System.Text.RegularExpressions;
using NUnit.Framework;

namespace CompanyName.MyMeetings.ArchTests.Quartz
{
    /// <summary>
    /// Quartz's StdSchedulerFactory returns an already created scheduler with the same instance name, so modules
    /// that reuse a name share one scheduler and stopping one module stops the others' jobs.
    /// UserAccess and Payments once reused "Meetings".
    /// </summary>
    [TestFixture]
    public class QuartzSchedulerTests
    {
        [Test]
        public void EachModule_UsesItsOwnSchedulerInstanceName()
        {
            var modulesDirectory = FindModulesDirectory();

            var instanceNames = Directory
                .GetFiles(modulesDirectory, "QuartzStartup.cs", SearchOption.AllDirectories)
                .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                .ToDictionary(
                    path => Path.GetRelativePath(modulesDirectory, path).Split(Path.DirectorySeparatorChar)[0],
                    path => Regex.Match(File.ReadAllText(path), "\"quartz\\.scheduler\\.instanceName\",\\s*\"(\\w+)\"").Groups[1].Value);

            Assert.That(instanceNames, Has.Count.EqualTo(5));
            Assert.That(instanceNames, Is.All.Matches<KeyValuePair<string, string>>(x => x.Key == x.Value));
        }

        private static string FindModulesDirectory()
        {
            for (var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); directory != null; directory = directory.Parent)
            {
                var candidate = Path.Combine(directory.FullName, "Modules");
                if (Directory.Exists(Path.Combine(candidate, "Meetings")))
                {
                    return candidate;
                }
            }

            throw new DirectoryNotFoundException("Could not find the Modules directory above the test directory.");
        }
    }
}
