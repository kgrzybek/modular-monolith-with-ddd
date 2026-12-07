using System.Text.Json;
using NUnit.Framework;

namespace CompanyName.MyMeetings.ArchTests.Api
{
    /// <summary>
    /// The client secret and the text encryption key are not committed for every environment: appsettings.json,
    /// which every environment loads, must not contain them. Development and the Docker Compose stack supply
    /// demo values; any other environment configures its own.
    /// </summary>
    [TestFixture]
    public class SecretSettingsTests
    {
        private static readonly string[] SecretSettings = ["Identity:ClientSecret", "Security:TextEncryptionKey"];

        [Test]
        public void AppSettings_DoesNotContainSecrets()
        {
            var settings = ReadSettings("appsettings.json");

            Assert.That(SecretSettings.Where(key => GetSetting(settings, key) != null), Is.Empty);
        }

        [Test]
        public void DevelopmentSettings_ProvideEverySecret()
        {
            var settings = ReadSettings("appsettings.Development.json");

            Assert.That(SecretSettings.Where(key => string.IsNullOrWhiteSpace(GetSetting(settings, key))), Is.Empty);
        }

        [Test]
        public void DockerCompose_ProvidesEverySecret()
        {
            var compose = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "docker-compose.yml"));

            Assert.That(
                SecretSettings.Select(key => $"Meetings_{key.Replace(":", "__", StringComparison.Ordinal)}:")
                    .Where(variable => !compose.Contains(variable, StringComparison.Ordinal)),
                Is.Empty);
        }

        private static JsonElement ReadSettings(string fileName)
        {
            var path = Path.Combine(FindRepositoryRoot(), "src", "API", "CompanyName.MyMeetings.API", fileName);
            var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
            return JsonDocument.Parse(File.ReadAllText(path), options).RootElement.Clone();
        }

        private static string GetSetting(JsonElement settings, string key)
        {
            var element = settings;
            foreach (var part in key.Split(':'))
            {
                if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(part, out element))
                {
                    return null;
                }
            }

            return element.ValueKind == JsonValueKind.String ? element.GetString() : element.ToString();
        }

        private static string FindRepositoryRoot()
        {
            for (var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); directory != null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "docker-compose.yml")))
                {
                    return directory.FullName;
                }
            }

            throw new DirectoryNotFoundException("Could not find the repository root above the test directory.");
        }
    }
}
