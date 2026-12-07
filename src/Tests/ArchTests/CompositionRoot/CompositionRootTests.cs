using System.Reflection;
using Autofac;
using Autofac.Core;
using CompanyName.MyMeetings.BuildingBlocks.Application;
using CompanyName.MyMeetings.BuildingBlocks.Application.Emails;
using CompanyName.MyMeetings.BuildingBlocks.Domain.Mediation;
using CompanyName.MyMeetings.BuildingBlocks.Infrastructure.Emails;
using CompanyName.MyMeetings.BuildingBlocks.Infrastructure.EventBus;
using CompanyName.MyMeetings.Modules.Administration.Infrastructure.Configuration;
using CompanyName.MyMeetings.Modules.Meetings.Infrastructure.Configuration;
using CompanyName.MyMeetings.Modules.Payments.Infrastructure.Configuration;
using CompanyName.MyMeetings.Modules.Registrations.Infrastructure.Configuration;
using CompanyName.MyMeetings.Modules.UserAccess.Infrastructure.Configuration;
using NSubstitute;
using NUnit.Framework;
using Serilog.Core;

namespace CompanyName.MyMeetings.ArchTests.CompositionRoot
{
    /// <summary>
    /// Builds each module's Autofac container without a database and resolves every mediator handler,
    /// so that registration and decorator problems (for example circular dependencies) fail fast
    /// instead of surfacing at runtime or only in integration tests.
    /// </summary>
    [TestFixture]
    public class CompositionRootTests
    {
        private static readonly Type[] HandlerServiceDefinitions =
        [
            typeof(IRequestHandler<>),
            typeof(IRequestHandler<,>),
            typeof(INotificationHandler<>)
        ];

        public static IEnumerable<Type> ModuleStartups =>
        [
            typeof(AdministrationStartup),
            typeof(MeetingsStartup),
            typeof(PaymentsStartup),
            typeof(RegistrationsStartup),
            typeof(UserAccessStartup)
        ];

        [TestCaseSource(nameof(ModuleStartups))]
        public void AllHandlers_CanBeResolved(Type moduleStartup)
        {
            using var container = BuildModuleContainer(moduleStartup);

            var handlerServices = GetHandlerServices(container);
            Assert.That(handlerServices, Is.Not.Empty);

            List<string> failures = [];
            foreach (var handlerService in handlerServices)
            {
                using var scope = container.BeginLifetimeScope();
                try
                {
                    scope.Resolve(handlerService);
                }
                catch (DependencyResolutionException exception)
                {
                    failures.Add($"{handlerService}: {exception.Message}");
                }
            }

            Assert.That(failures, Is.Empty);
        }

        [TestCaseSource(nameof(ModuleStartups))]
        public void CommandHandlers_AreDecorated(Type moduleStartup)
        {
            using var container = BuildModuleContainer(moduleStartup);

            var commandHandlerServices = GetHandlerServices(container)
                .Where(x => x.GetGenericTypeDefinition() != typeof(INotificationHandler<>))
                .Where(x => IsCommand(x.GetGenericArguments()[0]))
                .ToList();
            Assert.That(commandHandlerServices, Is.Not.Empty);

            List<string> failures = [];
            foreach (var commandHandlerService in commandHandlerServices)
            {
                using var scope = container.BeginLifetimeScope();
                var chain = GetDecoratorChain(scope.Resolve(commandHandlerService));
                var chainDescription = string.Join(" -> ", chain);

                // The mediator resolves IRequestHandler<TCommand>; every command must be logged, then validated,
                // then run in a unit of work, in exactly this order and once each.
                string[] expectedDecorators = ["LoggingCommandHandler", "ValidationCommandHandler", "UnitOfWorkCommandHandler"];
                var isExpectedChain = chain.Count == expectedDecorators.Length + 1 &&
                    expectedDecorators.Select((prefix, i) => chain[i].StartsWith(prefix, StringComparison.Ordinal)).All(x => x) &&
                    !chain[^1].Contains("Decorator", StringComparison.Ordinal);
                if (!isExpectedChain)
                {
                    failures.Add($"{commandHandlerService}: {chainDescription}");
                }
            }

            Assert.That(failures, Is.Empty);
        }

        private static IContainer BuildModuleContainer(Type moduleStartup)
        {
            // The private "Configure..." method builds the container without starting Quartz or connecting to the database.
            var configureMethod = moduleStartup
                .GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
                .Single(x => x.Name.StartsWith("Configure", StringComparison.Ordinal) && x.ReturnType == typeof(void));

            var arguments = configureMethod.GetParameters().Select(CreateArgument).ToArray();
            configureMethod.Invoke(null, arguments);

            var containerField = moduleStartup.GetField("_container", BindingFlags.NonPublic | BindingFlags.Static);
            return (IContainer)containerField!.GetValue(null);
        }

        private static object CreateArgument(ParameterInfo parameter)
        {
            var type = parameter.ParameterType;

            if (type == typeof(string))
            {
                return parameter.Name == "connectionString"
                    ? "Server=127.0.0.1,1;Database=CompositionRootTests;User=sa;Password=unused;Encrypt=False"
                    : "CompositionRootTestsKey1";
            }

            if (type == typeof(Serilog.ILogger))
            {
                return Logger.None;
            }

            if (type == typeof(EmailsConfiguration))
            {
                return new EmailsConfiguration("composition-root-tests@mymeetings.com");
            }

            if (type == typeof(bool))
            {
                return false;
            }

            if (type == typeof(IExecutionContextAccessor) || type == typeof(IEventsBus) || type == typeof(IEmailSender))
            {
                return Substitute.For([type], []);
            }

            if (parameter.HasDefaultValue)
            {
                return parameter.DefaultValue;
            }

            throw new NotSupportedException($"No test value for parameter {parameter.Name} of type {type}.");
        }

        private static List<Type> GetHandlerServices(IContainer container)
        {
            return container.ComponentRegistry.Registrations
                .SelectMany(x => x.Services)
                .OfType<IServiceWithType>()
                .Select(x => x.ServiceType)
                .Where(x => x.IsGenericType && !x.ContainsGenericParameters)
                .Where(x => HandlerServiceDefinitions.Contains(x.GetGenericTypeDefinition()))
                .Distinct()
                .ToList();
        }

        private static bool IsCommand(Type requestType)
        {
            return requestType.GetInterfaces().Any(x => x.Name is "ICommand" or "ICommand`1");
        }

        private static List<string> GetDecoratorChain(object handler)
        {
            List<string> chain = [];
            var current = handler;
            while (current != null)
            {
                var type = current.GetType();
                chain.Add(type.IsGenericType ? type.Name[..type.Name.IndexOf('`')] : type.Name);

                current = type
                    .GetField("_decorated", BindingFlags.NonPublic | BindingFlags.Instance)?
                    .GetValue(current);
            }

            return chain;
        }
    }
}
