using System.Reflection;
using System.Security.Claims;
using System.Text.RegularExpressions;
using CompanyName.MyMeetings.API.Configuration.Authorization;
using CompanyName.MyMeetings.ArchTests.SeedWork;
using CompanyName.MyMeetings.BuildingBlocks.Application;
using CompanyName.MyMeetings.Modules.UserAccess.Application.Authorization.GetUserPermissions;
using CompanyName.MyMeetings.Modules.UserAccess.Application.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NUnit.Framework;

namespace CompanyName.MyMeetings.ArchTests.Api
{
    /// <summary>
    /// Permission checks must be enforced in every build configuration: Release builds used to skip them.
    /// </summary>
    [TestFixture]
    public class PermissionAuthorizationTests : TestBase
    {
        private const string PolicyName = "HasPermission";

        private static readonly Type HasPermissionAttributeType =
            ApiAssembly.GetType("CompanyName.MyMeetings.API.Configuration.Authorization.HasPermissionAttribute", throwOnError: true);

        [Test]
        public async Task User_WithoutTheRequiredPermission_IsDenied()
        {
            var result = await Authorize(requiredPermission: "CreateNewMeeting", grantedPermissions: ["GetMeetingDetails"]);

            Assert.That(result.Succeeded, Is.False);
        }

        [Test]
        public async Task User_WithTheRequiredPermission_IsAllowed()
        {
            var result = await Authorize(requiredPermission: "CreateNewMeeting", grantedPermissions: ["GetMeetingDetails", "CreateNewMeeting"]);

            Assert.That(result.Succeeded, Is.True);
        }

        [Test]
        public async Task AnonymousUser_IsDenied_WithoutLookingUpPermissions()
        {
            // Used to throw "User context is not available" from the handler, which the API returned as 500 instead of 401.
            var userAccessModule = Substitute.For<IUserAccessModule>();

            var result = await Authorize(
                requiredPermission: "CreateNewMeeting",
                grantedPermissions: ["CreateNewMeeting"],
                authenticated: false,
                userAccessModule: userAccessModule);

            Assert.That(result.Succeeded, Is.False);
            await userAccessModule.DidNotReceiveWithAnyArgs().ExecuteQueryAsync(Arg.Any<GetUserPermissionsQuery>());
        }

        [Test]
        public void EveryPermissionRequiredByTheApi_IsGrantedToARole_InTheSeedData()
        {
            var required = ApiAssembly.GetTypes()
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Cast<MemberInfo>()
                    .Append(type))
                .SelectMany(member => member.GetCustomAttributes(HasPermissionAttributeType, inherit: false))
                .Select(attribute => (string)HasPermissionAttributeType.GetProperty("Name")!.GetValue(attribute))
                .ToHashSet();

            var seed = File.ReadAllText(FindSeedScript());
            var granted = Regex.Matches(seed, @"INSERT INTO users\.RolesToPermissions VALUES \('\w+',\s*'(\w+)'\)")
                .Select(match => match.Groups[1].Value)
                .ToHashSet();

            Assert.That(required, Is.Not.Empty);
            Assert.That(required.Except(granted), Is.Empty, "Permissions required by API endpoints but granted to no role in SeedDatabase.sql");
        }

        private static async Task<AuthorizationResult> Authorize(
            string requiredPermission, string[] grantedPermissions, bool authenticated = true, IUserAccessModule userAccessModule = null)
        {
            var userId = Guid.NewGuid();

            var executionContext = Substitute.For<IExecutionContextAccessor>();
            executionContext.UserId.Returns(userId);

            userAccessModule ??= Substitute.For<IUserAccessModule>();
            userAccessModule
                .ExecuteQueryAsync(Arg.Is<GetUserPermissionsQuery>(query => query.UserId == userId))
                .Returns(grantedPermissions.Select(code => new UserPermissionDto { Code = code }).ToList());

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton(executionContext);
            services.AddSingleton(userAccessModule);
            services.AddPermissionAuthorization();

            await using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();

            var attribute = Activator.CreateInstance(HasPermissionAttributeType, requiredPermission);
            var httpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            httpContext.SetEndpoint(new RouteEndpoint(
                _ => Task.CompletedTask,
                RoutePatternFactory.Parse("/test"),
                order: 0,
                new EndpointMetadataCollection(attribute),
                displayName: "test"));

            var user = authenticated
                ? new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", userId.ToString())], "test"))
                : new ClaimsPrincipal(new ClaimsIdentity());

            return await scope.ServiceProvider
                .GetRequiredService<IAuthorizationService>()
                .AuthorizeAsync(user, httpContext, PolicyName);
        }

        private static string FindSeedScript()
        {
            const string relativePath = "Database/CompanyName.MyMeetings.Database/Scripts/SeedDatabase.sql";
            for (var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); directory != null; directory = directory.Parent)
            {
                var candidate = Path.Combine(directory.FullName, relativePath);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            throw new FileNotFoundException($"Could not find {relativePath} above the test directory.");
        }
    }
}
