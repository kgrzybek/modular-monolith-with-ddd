using System.Data;
using CompanyName.MyMeetings.BuildingBlocks.Application.Emails;
using CompanyName.MyMeetings.BuildingBlocks.Domain;
using CompanyName.MyMeetings.BuildingBlocks.Infrastructure.Emails;
using CompanyName.MyMeetings.BuildingBlocks.Infrastructure.EventBus;
using CompanyName.MyMeetings.BuildingBlocks.IntegrationTests;
using CompanyName.MyMeetings.BuildingBlocks.IntegrationTests.Probing;
using CompanyName.MyMeetings.Modules.Administration.Application.Contracts;
using CompanyName.MyMeetings.Modules.Administration.Infrastructure;
using CompanyName.MyMeetings.Modules.Administration.Infrastructure.Configuration;
using CompanyName.MyMeetings.Modules.Meetings.Application.Contracts;
using CompanyName.MyMeetings.Modules.Meetings.Domain.SharedKernel;
using CompanyName.MyMeetings.Modules.Meetings.Infrastructure;
using CompanyName.MyMeetings.Modules.Meetings.Infrastructure.Configuration;
using CompanyName.MyMeetings.Modules.Registrations.Application.Contracts;
using CompanyName.MyMeetings.Modules.Registrations.Infrastructure;
using CompanyName.MyMeetings.Modules.Registrations.Infrastructure.Configuration;
using CompanyName.MyMeetings.Modules.UserAccess.Application.Contracts;
using CompanyName.MyMeetings.Modules.UserAccess.Infrastructure;
using CompanyName.MyMeetings.Modules.UserAccess.Infrastructure.Configuration;
using Dapper;
using Microsoft.Data.SqlClient;
using NSubstitute;
using NUnit.Framework;
using Serilog;

namespace CompanyName.MyMeetings.IntegrationTests.SeedWork
{
    public class TestBase
    {
        protected string ConnectionString { get; private set; }

        protected ILogger Logger { get; private set; }

        protected IAdministrationModule AdministrationModule { get; private set; }

        protected IMeetingsModule MeetingsModule { get; private set; }

        protected IRegistrationsModule RegistrationsModule { get; private set; }

        protected IUserAccessModule UserAccessModule { get; private set; }

        protected IEmailSender EmailSender { get; private set; }

        protected ExecutionContextMock ExecutionContext { get; private set; }

        protected IEventsBus EventsBus { get; private set; }

        [SetUp]
        public async Task BeforeEachTest()
        {
            const string connectionStringEnvironmentVariable =
                "ASPNETCORE_MyMeetings_IntegrationTests_ConnectionString";
            ConnectionString = EnvironmentVariablesProvider.GetVariable(connectionStringEnvironmentVariable);
            if (ConnectionString == null)
            {
                throw new ApplicationException(
                    $"Define connection string to integration tests database using environment variable: {connectionStringEnvironmentVariable}");
            }

            using (var sqlConnection = new SqlConnection(ConnectionString))
            {
                await ClearDatabase(sqlConnection);
            }

            Logger = new LoggerConfiguration()
                .Enrich.FromLogContext()
                .WriteTo.Console(
                    outputTemplate:
                    "[{Timestamp:HH:mm:ss} {Level:u3}] [{Module}] [{Context}] {Message:lj}{NewLine}{Exception}")
                .CreateLogger();

            EmailSender = Substitute.For<IEmailSender>();
            ExecutionContext = new ExecutionContextMock(Guid.NewGuid());

            // The in-memory bus is a process-wide singleton: drop the previous test's subscriptions,
            // otherwise every event is delivered once per earlier test and the duplicate inbox insert fails.
            InMemoryEventBus.Instance.Reset();
            EventsBus = new InMemoryEventBusClient(Logger);

            AdministrationStartup.Initialize(
                ConnectionString,
                ExecutionContext,
                Logger,
                EventsBus);

            MeetingsStartup.Initialize(
                ConnectionString,
                ExecutionContext,
                Logger,
                new EmailsConfiguration("from@email.com"),
                EventsBus);

            RegistrationsStartup.Initialize(
                ConnectionString,
                ExecutionContext,
                Logger,
                new EmailsConfiguration("from@email.com"),
                "IntegrationTestsKey",
                EmailSender,
                EventsBus);

            UserAccessStartup.Initialize(
                ConnectionString,
                ExecutionContext,
                Logger,
                new EmailsConfiguration("from@email.com"),
                "IntegrationTestsKey",
                EmailSender,
                EventsBus);

            AdministrationModule = new AdministrationModule();
            MeetingsModule = new MeetingsModule();
            RegistrationsModule = new RegistrationsModule();
            UserAccessModule = new UserAccessModule();
        }

        [TearDown]
        public void AfterEachTest()
        {
            MeetingsStartup.Stop();
            AdministrationStartup.Stop();
            SystemClock.Reset();
        }

        protected static void AssertBrokenRule<TRule>(Func<Task> testDelegate)
            where TRule : class, IBusinessRule
        {
            var message = $"Expected {typeof(TRule).Name} broken rule";
            var businessRuleValidationException =
                Assert.CatchAsync<BusinessRuleValidationException>(testDelegate, message);
            if (businessRuleValidationException != null)
            {
                Assert.That(businessRuleValidationException.BrokenRule, Is.TypeOf<TRule>(), message);
            }
        }

        protected static async Task AssertEventually(IProbe probe, int timeout)
        {
            await new Poller(timeout).CheckAsync(probe);
        }

        private static async Task ClearDatabase(IDbConnection connection)
        {
            const string sql = "DELETE FROM [administration].[InboxMessages] " +
                               "DELETE FROM [administration].[InternalCommands] " +
                               "DELETE FROM [administration].[OutboxMessages] " +
                               "DELETE FROM [administration].[MeetingGroupProposals] " +
                               "DELETE FROM [administration].[Members] " +
                               "DELETE FROM [meetings].[InboxMessages] " +
                               "DELETE FROM [meetings].[InternalCommands] " +
                               "DELETE FROM [meetings].[OutboxMessages] " +
                               "DELETE FROM [meetings].[MeetingAttendees] " +
                               "DELETE FROM [meetings].[MeetingGroupMembers] " +
                               "DELETE FROM [meetings].[MeetingGroupProposals] " +
                               "DELETE FROM [meetings].[MeetingGroups] " +
                               "DELETE FROM [meetings].[MeetingNotAttendees] " +
                               "DELETE FROM [meetings].[MeetingCommentingConfigurations] " +
                               "DELETE FROM [meetings].[Meetings] " +
                               "DELETE FROM [meetings].[MeetingWaitlistMembers] " +
                               "DELETE FROM [meetings].[Members] " +
                               "DELETE FROM [registrations].[InboxMessages] " +
                               "DELETE FROM [registrations].[InternalCommands] " +
                               "DELETE FROM [registrations].[OutboxMessages] " +
                               "DELETE FROM [registrations].[UserRegistrations] " +
                               "DELETE FROM [users].[InboxMessages] " +
                               "DELETE FROM [users].[InternalCommands] " +
                               "DELETE FROM [users].[OutboxMessages] " +
                               "DELETE FROM [users].[UserRoles] " +
                               "DELETE FROM [users].[Users] ";

            await connection.ExecuteScalarAsync(sql);
        }
    }
}