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

        [Test]
        public void EachModule_SetsTheQuartzLogProvider_BeforeBuildingItsScheduler()
        {
            // Quartz 4 resolves its loggers when the scheduler is built; a provider set afterwards is never used,
            // and job failures are then not logged at all.
            var startups = Directory
                .GetFiles(FindModulesDirectory(), "QuartzStartup.cs", SearchOption.AllDirectories)
                .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                .ToList();

            Assert.That(startups, Has.Count.EqualTo(5));
            Assert.That(
                startups.Where(path =>
                {
                    var source = File.ReadAllText(path);
                    var setProvider = source.IndexOf("LogProvider.SetLogProvider(", StringComparison.Ordinal);
                    var build = source.IndexOf("QuartzSchedulerBuilder", StringComparison.Ordinal);
                    return setProvider < 0 || build < 0 || setProvider > build;
                }),
                Is.Empty);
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
