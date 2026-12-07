using Autofac;
using CompanyName.MyMeetings.BuildingBlocks.Domain;
using CompanyName.MyMeetings.Modules.Payments.Application.Configuration.Projections;
using CompanyName.MyMeetings.Modules.Payments.Infrastructure.Configuration;
using Newtonsoft.Json;
using Serilog;

namespace CompanyName.MyMeetings.Modules.Payments.Infrastructure.AggregateStore
{
    /// <summary>
    /// Feeds every event in the event store to the projectors, in position order, starting after the stored
    /// checkpoint. Polls for new events; a failing event is retried until it succeeds and is never skipped.
    /// </summary>
    public class SubscriptionsManager
    {
        private const int BatchSize = 100;

        private static readonly TimeSpan PollingInterval = TimeSpan.FromMilliseconds(500);

        private readonly ILogger _logger;

        private CancellationTokenSource _cancellation;

        private Task _subscription;

        public SubscriptionsManager(ILogger logger)
        {
            _logger = logger;
        }

        public void Start()
        {
            long? checkpoint;

            using (var scope = PaymentsCompositionRoot.BeginLifetimeScope())
            {
                var checkpointStore = scope.Resolve<ICheckpointStore>();

                checkpoint = checkpointStore.GetCheckpoint(SubscriptionCode.All);
            }

            _cancellation = new CancellationTokenSource();
            var cancellationToken = _cancellation.Token;
            _subscription = Task.Run(() => Run(checkpoint, cancellationToken));
        }

        /// <summary>
        /// Stops polling and waits until the event being projected, if any, is done.
        /// </summary>
        public void Stop()
        {
            if (_cancellation == null)
            {
                return;
            }

            _cancellation.Cancel();
            _subscription.GetAwaiter().GetResult();
            _cancellation.Dispose();
            _cancellation = null;
        }

        private static async Task Project(EventStoreMessage message)
        {
            var type = DomainEventTypeMappings.Dictionary[message.Type];
            var domainEvent = JsonConvert.DeserializeObject(message.JsonData, type) as IDomainEvent;

            using var scope = PaymentsCompositionRoot.BeginLifetimeScope();

            var projectors = scope.Resolve<IList<IProjector>>();

            foreach (var projector in projectors)
            {
                await projector.Project(domainEvent);
            }

            var checkpointStore = scope.Resolve<ICheckpointStore>();
            await checkpointStore.StoreCheckpoint(SubscriptionCode.All, message.Position);
        }

        private async Task Run(long? checkpoint, CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var batchWasFull = false;
                try
                {
                    IReadOnlyList<EventStoreMessage> messages;
                    using (var scope = PaymentsCompositionRoot.BeginLifetimeScope())
                    {
                        messages = await scope.Resolve<SqlServerEventStore>().ReadAllForwards(checkpoint, BatchSize);
                    }

                    batchWasFull = messages.Count == BatchSize;
                    foreach (var message in messages)
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            return;
                        }

                        await Project(message);
                        checkpoint = message.Position;
                    }
                }
                catch (Exception exception)
                {
                    _logger.Error(exception, "Projecting events after position {Position} failed; retrying", checkpoint);
                }

                if (batchWasFull)
                {
                    continue;
                }

                try
                {
                    await Task.Delay(PollingInterval, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }
}
