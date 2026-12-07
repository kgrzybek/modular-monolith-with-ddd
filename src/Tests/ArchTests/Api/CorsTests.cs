using System.Net;
using System.Text.Json;
using CompanyName.MyMeetings.API.Configuration.Cors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;

namespace CompanyName.MyMeetings.ArchTests.Api
{
    [TestFixture]
    public class CorsTests
    {
        private const string FrontEnd = "http://localhost:3000";

        [Test]
        public async Task ConfiguredOrigin_IsAllowed()
        {
            using var response = await Get([FrontEnd], FrontEnd);

            Assert.That(AllowedOrigin(response), Is.EqualTo(FrontEnd));
        }

        [Test]
        public async Task OtherOrigin_IsNotAllowed()
        {
            using var response = await Get([FrontEnd], "http://evil.example");

            Assert.That(AllowedOrigin(response), Is.Null);
        }

        [Test]
        public async Task NoConfiguredOrigins_AllowsNoCrossOriginRequests()
        {
            using var response = await Get([], FrontEnd);

            Assert.That(AllowedOrigin(response), Is.Null);
        }

        [Test]
        public async Task Preflight_ForAnAuthorizedPost_IsAllowedFromTheConfiguredOrigin()
        {
            using var host = await StartApi([FrontEnd]);
            using var request = new HttpRequestMessage(HttpMethod.Options, "/api/test");
            request.Headers.Add("Origin", FrontEnd);
            request.Headers.Add("Access-Control-Request-Method", "POST");
            request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");

            using var response = await host.GetTestClient().SendAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(AllowedOrigin(response), Is.EqualTo(FrontEnd));
            Assert.That(response.Headers.GetValues("Access-Control-Allow-Headers").Single(), Does.Contain("authorization"));
            Assert.That(response.Headers.Contains("Access-Control-Allow-Credentials"), Is.False);
        }

        [TestCase("*")]
        [TestCase("http://*.example.com")]
        [TestCase("localhost:3000")]
        [TestCase("http://localhost:3000/app")]
        [TestCase("ftp://localhost")]
        [TestCase("")]
        public void InvalidOrigin_FailsWithAMessageNamingIt(string origin)
        {
            var services = new ServiceCollection();

            var exception = Assert.Throws<InvalidOperationException>(() => services.AddConfiguredCors([origin]));

            Assert.That(exception!.Message, Does.Contain($"'{origin}'"));
        }

        [Test]
        public void TrailingSlash_IsAccepted()
        {
            Assert.DoesNotThrow(() => new ServiceCollection().AddConfiguredCors([FrontEnd + "/"]));
        }

        [Test]
        public void DevelopmentSettingsAndDockerCompose_AllowTheFrontEnd()
        {
            var root = FindRepositoryRoot();
            var development = JsonDocument.Parse(
                File.ReadAllText(Path.Combine(root, "src", "API", "CompanyName.MyMeetings.API", "appsettings.Development.json")),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var developmentOrigins = development.RootElement.GetProperty("Cors").GetProperty("AllowedOrigins")
                .EnumerateArray().Select(origin => origin.GetString());
            var compose = File.ReadAllText(Path.Combine(root, "docker-compose.yml"));

            Assert.That(developmentOrigins, Does.Contain(FrontEnd));
            Assert.That(compose, Does.Contain("Meetings_Cors__AllowedOrigins__0: ${MYMEETINGS_CORS_ORIGIN:-" + FrontEnd + "}"));
        }

        private static string AllowedOrigin(HttpResponseMessage response)
        {
            return response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values) ? values.Single() : null;
        }

        private static async Task<HttpResponseMessage> Get(string[] allowedOrigins, string origin)
        {
            using var host = await StartApi(allowedOrigins);
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/test");
            request.Headers.Add("Origin", origin);
            return await host.GetTestClient().SendAsync(request);
        }

        private static async Task<IHost> StartApi(string[] allowedOrigins)
        {
            var host = new HostBuilder()
                .ConfigureWebHost(webHost => webHost
                    .UseTestServer()
                    .ConfigureServices(services => services.AddRouting().AddConfiguredCors(allowedOrigins))
                    .Configure(app => app
                        .UseCors()
                        .UseRouting()
                        .UseEndpoints(endpoints => endpoints.MapGet("/api/test", () => "ok"))))
                .Build();
            await host.StartAsync();
            return host;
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
