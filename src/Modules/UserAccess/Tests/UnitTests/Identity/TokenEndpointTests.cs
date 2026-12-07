using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using CompanyName.MyMeetings.Modules.UserAccess.Application.Authentication.Authenticate;
using CompanyName.MyMeetings.Modules.UserAccess.Application.Contracts;
using CompanyName.MyMeetings.Modules.UserAccess.Infrastructure.Configuration.Identity;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.JsonWebTokens;
using NSubstitute;
using NUnit.Framework;

namespace CompanyName.MyMeetings.Modules.UserAccess.Domain.UnitTests.Identity
{
    /// <summary>
    /// Pins the token endpoint contract that API clients rely on (see API/RequestExamples/Authentication.http):
    /// POST /connect/token with the password grant and the "ro.client" client returns a bearer access token
    /// that the API accepts, carrying the "sub", "name" and "email" claims.
    /// </summary>
    [TestFixture]
    public class TokenEndpointTests
    {
        private const string Login = "testMember@mail.com";
        private const string Password = "testMemberPass";

        private static readonly Guid UserId = Guid.Parse("8c3a1f8e-4b6f-4a49-9a8e-0d2f7b1c5e11");

        private IUserAccessModule _userAccessModule;
        private IHost _host;
        private HttpClient _client;

        [SetUp]
        public async Task SetUp()
        {
            _userAccessModule = Substitute.For<IUserAccessModule>();
            _userAccessModule
                .ExecuteCommandAsync(Arg.Any<AuthenticateCommand>())
                .Returns(call =>
                {
                    var command = call.Arg<AuthenticateCommand>();
                    return command.Login == Login && command.Password == Password
                        ? new AuthenticationResult(new UserDto
                        {
                            Id = UserId,
                            Login = Login,
                            Name = "Test Member",
                            Email = Login,
                            Claims =
                            [
                                new Claim(CustomClaimTypes.Name, "Test Member"),
                                new Claim(CustomClaimTypes.Email, Login)
                            ]
                        })
                        : new AuthenticationResult("Incorrect login or password");
                });

            (_host, _client) = await StartApi(_userAccessModule, requireHttps: false);
        }

        [TearDown]
        public async Task TearDown()
        {
            _client.Dispose();
            await _host.StopAsync();
            _host.Dispose();
        }

        [Test]
        public async Task PasswordGrant_WithValidCredentials_ReturnsBearerAccessToken()
        {
            var response = await RequestToken();

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var body = await ReadJson(response);
            body.GetProperty("token_type").GetString().Should().Be("Bearer");
            body.GetProperty("expires_in").GetInt32().Should().BeCloseTo(3600, 5, "access tokens live for one hour, as with IdentityServer4");

            var token = new JsonWebToken(body.GetProperty("access_token").GetString());
            token.Subject.Should().Be(UserId.ToString());
            token.GetClaim(CustomClaimTypes.Name).Value.Should().Be("Test Member");
            token.GetClaim(CustomClaimTypes.Email).Value.Should().Be(Login);
            token.Audiences.Should().Equal("myMeetingsAPI");
            token.GetClaim("scope").Value.Split(' ').Should().Contain("all");

            await _userAccessModule.Received(1).ExecuteCommandAsync(
                Arg.Is<AuthenticateCommand>(x => x.Login == Login && x.Password == Password));
        }

        [Test]
        public async Task AccessToken_IsAcceptedByTheApi_AndExposesTheSubjectClaim()
        {
            var accessToken = (await ReadJson(await RequestToken())).GetProperty("access_token").GetString();

            using var request = new HttpRequestMessage(HttpMethod.Get, "/whoami");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            var response = await _client.SendAsync(request);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            (await response.Content.ReadAsStringAsync()).Should().Be(UserId.ToString());
        }

        [Test]
        public async Task Api_WithoutToken_ReturnsUnauthorized()
        {
            var response = await _client.GetAsync("/whoami");

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Test]
        public async Task Api_WithTamperedToken_ReturnsUnauthorized()
        {
            var accessToken = (await ReadJson(await RequestToken())).GetProperty("access_token").GetString();
            var parts = accessToken.Split('.');
            var tampered = $"{parts[0]}.{parts[1]}.{(parts[2][0] == 'A' ? 'B' : 'A')}{parts[2][1..]}";

            using var request = new HttpRequestMessage(HttpMethod.Get, "/whoami");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tampered);
            var response = await _client.SendAsync(request);

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Test]
        public async Task PasswordGrant_WithWrongPassword_ReturnsInvalidGrant()
        {
            var response = await RequestToken(password: "wrong");

            await ShouldBeError(response, "invalid_grant", "Incorrect login or password");
        }

        [Test]
        public async Task PasswordGrant_WithWrongClientSecret_ReturnsInvalidClient()
        {
            var response = await RequestToken(clientSecret: "not-the-secret");

            await ShouldBeError(response, "invalid_client");
            await _userAccessModule.DidNotReceive().ExecuteCommandAsync(Arg.Any<AuthenticateCommand>());
        }

        [Test]
        public async Task PasswordGrant_WithUnknownClient_ReturnsInvalidClient()
        {
            var response = await RequestToken(clientId: "someone.else");

            await ShouldBeError(response, "invalid_client");
        }

        [Test]
        public async Task PasswordGrant_WithUnknownScope_ReturnsInvalidScope()
        {
            var response = await RequestToken(scope: "all admin");

            await ShouldBeError(response, "invalid_scope");
        }

        [Test]
        public async Task ClientCredentialsGrant_IsNotSupported()
        {
            var response = await _client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = "ro.client",
                ["client_secret"] = "secret"
            }));

            await ShouldBeError(response, "unsupported_grant_type");
        }

        [Test]
        public async Task TokenEndpoint_WhenHttpsIsRequired_RejectsPlainHttp()
        {
            var (host, client) = await StartApi(_userAccessModule, requireHttps: true);
            try
            {
                var response = await client.PostAsync("/connect/token", TokenRequest(Login, Password, "ro.client", "secret", null));

                await ShouldBeError(response, "invalid_request");
            }
            finally
            {
                client.Dispose();
                await host.StopAsync();
                host.Dispose();
            }
        }

        [Test]
        public async Task PasswordGrant_UsesTheConfiguredClientSecret()
        {
            var (host, client) = await StartApi(_userAccessModule, requireHttps: false, clientSecret: "configured-secret");
            try
            {
                var accepted = await client.PostAsync("/connect/token", TokenRequest(Login, Password, "ro.client", "configured-secret", null));
                var oldDefault = await client.PostAsync("/connect/token", TokenRequest(Login, Password, "ro.client", "secret", null));

                accepted.IsSuccessStatusCode.Should().BeTrue();
                await ShouldBeError(oldDefault, "invalid_client");
            }
            finally
            {
                client.Dispose();
                await host.StopAsync();
                host.Dispose();
            }
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("  ")]
        public void ConfigureIdentityService_WithoutClientSecret_Throws(string clientSecret)
        {
            var services = new ServiceCollection();

            var act = () => services.ConfigureIdentityService(requireHttps: false, clientSecret);

            act.Should().Throw<ArgumentException>().WithParameterName("clientSecret");
        }

        private static async Task<(IHost Host, HttpClient Client)> StartApi(
            IUserAccessModule userAccessModule, bool requireHttps, string clientSecret = "secret")
        {
            var host = new HostBuilder()
                .ConfigureWebHost(webHost => webHost
                    .UseTestServer()
                    .ConfigureServices(services =>
                    {
                        services.AddRouting();
                        services.AddSingleton(userAccessModule);
                        services.ConfigureIdentityService(requireHttps, clientSecret);
                        services.AddAuthorization();
                    })
                    .Configure(app =>
                    {
                        app.UseRouting();
                        app.UseAuthentication();
                        app.UseAuthorization();
                        app.UseEndpoints(endpoints => endpoints
                            .MapGet("/whoami", (ClaimsPrincipal user) => user.FindFirst("sub")?.Value)
                            .RequireAuthorization());
                    }))
                .Build();

            await host.StartAsync();
            return (host, host.GetTestClient());
        }

        private static FormUrlEncodedContent TokenRequest(
            string username, string password, string clientId, string clientSecret, string scope)
        {
            var form = new Dictionary<string, string>
            {
                ["grant_type"] = "password",
                ["username"] = username,
                ["password"] = password,
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret
            };
            if (scope != null)
            {
                form["scope"] = scope;
            }

            return new FormUrlEncodedContent(form);
        }

        private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
        {
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        }

        private static async Task ShouldBeError(HttpResponseMessage response, string error, string description = null)
        {
            response.IsSuccessStatusCode.Should().BeFalse();
            var body = await ReadJson(response);
            body.GetProperty("error").GetString().Should().Be(error);
            if (description != null)
            {
                body.GetProperty("error_description").GetString().Should().Be(description);
            }
        }

        private Task<HttpResponseMessage> RequestToken(
            string password = Password, string clientId = "ro.client", string clientSecret = "secret", string scope = null)
        {
            return _client.PostAsync("/connect/token", TokenRequest(Login, password, clientId, clientSecret, scope));
        }
    }
}
