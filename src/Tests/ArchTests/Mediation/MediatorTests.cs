using Autofac;
using CompanyName.MyMeetings.BuildingBlocks.Domain.Mediation;
using CompanyName.MyMeetings.BuildingBlocks.Infrastructure;
using CompanyName.MyMeetings.BuildingBlocks.Infrastructure.Mediation;
using NUnit.Framework;

namespace CompanyName.MyMeetings.ArchTests.Mediation
{
    [TestFixture]
    public class MediatorTests
    {
        [Test]
        public async Task Send_CallsTheRequestHandler_WithTheCancellationToken()
        {
            var calls = new List<string>();
            using var container = BuildContainer(builder => builder.RegisterInstance(new Handler(calls)).AsImplementedInterfaces());
            using var cancellation = new CancellationTokenSource();

            await container.Resolve<IMediator>().Send(new DoSomething("a"), cancellation.Token);

            Assert.That(calls, Is.EqualTo(new[] { $"do:a:{cancellation.Token.GetHashCode()}" }));
        }

        [Test]
        public async Task Send_ReturnsTheHandlersResult()
        {
            using var container = BuildContainer(builder => builder.RegisterInstance(new Handler([])).AsImplementedInterfaces());

            var result = await container.Resolve<IMediator>().Send(new GetLength("abcd"));

            Assert.That(result, Is.EqualTo(4));
        }

        [Test]
        public void Send_WithoutAHandler_FailsNamingTheRequest()
        {
            using var container = BuildContainer(_ => { });

            var exception = Assert.ThrowsAsync<InvalidOperationException>(() => container.Resolve<IMediator>().Send(new DoSomething("a")));

            Assert.That(exception!.Message, Does.Contain(typeof(DoSomething).FullName));
        }

        [Test]
        public async Task Send_GoesThroughTheRegisteredDecorators()
        {
            var calls = new List<string>();
            using var container = BuildContainer(builder =>
            {
                builder.RegisterInstance(calls);
                builder.RegisterType<Handler>().AsImplementedInterfaces();
                builder.RegisterGenericDecorator(typeof(RecordingDecorator<>), typeof(IRequestHandler<>));
            });

            await container.Resolve<IMediator>().Send(new DoSomething("a"));

            Assert.That(calls, Has.Count.EqualTo(3));
            Assert.That(calls[0], Is.EqualTo("before"));
            Assert.That(calls[1], Does.StartWith("do:a:"));
            Assert.That(calls[2], Is.EqualTo("after"));
        }

        [Test]
        public async Task Send_ResolvesTheHandlerFromTheMediatorsScope()
        {
            using var container = BuildContainer(builder => builder.RegisterType<ScopedHandler>().AsSelf().AsImplementedInterfaces().InstancePerLifetimeScope());
            await using var scope = container.BeginLifetimeScope();

            var handledBy = await scope.Resolve<IMediator>().Send(new WhoHandles());

            Assert.That(handledBy, Is.SameAs(scope.Resolve<ScopedHandler>()));
            Assert.That(handledBy, Is.Not.SameAs(container.Resolve<ScopedHandler>()));
        }

        [Test]
        public async Task Publish_CallsEveryHandler_InRegistrationOrder()
        {
            var calls = new List<string>();
            using var container = BuildContainer(builder =>
            {
                builder.RegisterInstance(calls);
                builder.RegisterType<FirstListener>().AsImplementedInterfaces();
                builder.RegisterType<SecondListener>().AsImplementedInterfaces();
            });

            await container.Resolve<IMediator>().Publish(new SomethingHappened());

            Assert.That(calls, Is.EqualTo(new[] { "first", "second" }));
        }

        [Test]
        public async Task Publish_UsesTheRuntimeTypeOfTheNotification()
        {
            var calls = new List<string>();
            using var container = BuildContainer(builder =>
            {
                builder.RegisterInstance(calls);
                builder.RegisterType<FirstListener>().AsImplementedInterfaces();
            });
            INotification notification = new SomethingHappened();

            await container.Resolve<IMediator>().Publish(notification);

            Assert.That(calls, Is.EqualTo(new[] { "first" }));
        }

        [Test]
        public void Publish_StopsAtTheFirstFailingHandler()
        {
            var calls = new List<string>();
            using var container = BuildContainer(builder =>
            {
                builder.RegisterInstance(calls);
                builder.RegisterType<FailingListener>().AsImplementedInterfaces();
                builder.RegisterType<SecondListener>().AsImplementedInterfaces();
            });

            Assert.ThrowsAsync<InvalidOperationException>(() => container.Resolve<IMediator>().Publish(new SomethingHappened()));
            Assert.That(calls, Is.Empty);
        }

        [Test]
        public async Task Publish_WithoutHandlers_DoesNothing()
        {
            using var container = BuildContainer(_ => { });

            await container.Resolve<IMediator>().Publish(new SomethingHappened());
        }

        private static IContainer BuildContainer(Action<ContainerBuilder> register)
        {
            var builder = new ContainerBuilder();
            builder.RegisterType<ServiceProviderWrapper>().As<IServiceProvider>().InstancePerDependency();
            builder.RegisterType<Mediator>().As<IMediator>().InstancePerLifetimeScope();
            register(builder);
            return builder.Build();
        }

        public record DoSomething(string Value) : IRequest;

        public record GetLength(string Value) : IRequest<int>;

        public record WhoHandles : IRequest<ScopedHandler>;

        public record SomethingHappened : INotification;

        public class Handler(List<string> calls) : IRequestHandler<DoSomething>, IRequestHandler<GetLength, int>
        {
            public Task Handle(DoSomething request, CancellationToken cancellationToken)
            {
                calls.Add($"do:{request.Value}:{cancellationToken.GetHashCode()}");
                return Task.CompletedTask;
            }

            public Task<int> Handle(GetLength request, CancellationToken cancellationToken) => Task.FromResult(request.Value.Length);
        }

        public class ScopedHandler : IRequestHandler<WhoHandles, ScopedHandler>
        {
            public Task<ScopedHandler> Handle(WhoHandles request, CancellationToken cancellationToken) => Task.FromResult(this);
        }

        public class RecordingDecorator<T>(IRequestHandler<T> decorated, List<string> calls) : IRequestHandler<T>
            where T : IRequest
        {
            public async Task Handle(T request, CancellationToken cancellationToken)
            {
                calls.Add("before");
                await decorated.Handle(request, cancellationToken);
                calls.Add("after");
            }
        }

        public class FirstListener(List<string> calls) : INotificationHandler<SomethingHappened>
        {
            public Task Handle(SomethingHappened notification, CancellationToken cancellationToken)
            {
                calls.Add("first");
                return Task.CompletedTask;
            }
        }

        public class SecondListener(List<string> calls) : INotificationHandler<SomethingHappened>
        {
            public Task Handle(SomethingHappened notification, CancellationToken cancellationToken)
            {
                calls.Add("second");
                return Task.CompletedTask;
            }
        }

        public class FailingListener : INotificationHandler<SomethingHappened>
        {
            public Task Handle(SomethingHappened notification, CancellationToken cancellationToken) => throw new InvalidOperationException("listener failed");
        }
    }
}
