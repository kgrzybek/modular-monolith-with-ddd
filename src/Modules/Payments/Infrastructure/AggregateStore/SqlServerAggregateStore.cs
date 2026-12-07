using CompanyName.MyMeetings.BuildingBlocks.Domain;
using CompanyName.MyMeetings.BuildingBlocks.Infrastructure.Serialization;
using CompanyName.MyMeetings.Modules.Payments.Domain.SeedWork;
using Newtonsoft.Json;

namespace CompanyName.MyMeetings.Modules.Payments.Infrastructure.AggregateStore
{
    public class SqlServerAggregateStore : IAggregateStore
    {
        private readonly SqlServerEventStore _eventStore;

        private readonly List<IDomainEvent> _appendedChanges;

        private readonly List<AggregateToSave> _aggregatesToSave;

        public SqlServerAggregateStore(SqlServerEventStore eventStore)
        {
            _appendedChanges = [];

            _aggregatesToSave = [];
            _eventStore = eventStore;
        }

        public async Task Save()
        {
            foreach (var aggregateToSave in _aggregatesToSave)
            {
                await _eventStore.AppendToStream(
                    GetStreamId(aggregateToSave.Aggregate),
                    aggregateToSave.Aggregate.Version,
                    aggregateToSave.Messages);
            }

            _aggregatesToSave.Clear();
        }

        public async Task<T> Load<T>(AggregateId<T> aggregateId)
            where T : AggregateRoot
        {
            var streamId = GetStreamId(aggregateId);

            List<IDomainEvent> domainEvents = [];
            foreach (var message in await _eventStore.ReadStreamForwards(streamId))
            {
                Type type = DomainEventTypeMappings.Dictionary[message.Type];
                var domainEvent = JsonConvert.DeserializeObject(message.JsonData, type) as IDomainEvent;

                domainEvents.Add(domainEvent);
            }

            if (!domainEvents.Any())
            {
                return null;
            }

            var aggregate = (T)Activator.CreateInstance(typeof(T), true);

            aggregate.Load(domainEvents);

            return aggregate;
        }

        public List<IDomainEvent> GetChanges()
        {
            return _appendedChanges;
        }

        public void AppendChanges<T>(T aggregate)
            where T : AggregateRoot
        {
            _aggregatesToSave.Add(new AggregateToSave(aggregate, CreateStreamMessages(aggregate).ToList()));
        }

        public void ClearChanges()
        {
            _appendedChanges.Clear();
        }

        private class AggregateToSave
        {
            public AggregateToSave(AggregateRoot aggregate, List<NewEventStoreMessage> messages)
            {
                Aggregate = aggregate;
                Messages = messages;
            }

            public AggregateRoot Aggregate { get; }

            public List<NewEventStoreMessage> Messages { get; }
        }

        private NewEventStoreMessage[] CreateStreamMessages<T>(
            T aggregate)
            where T : AggregateRoot
        {
            List<NewEventStoreMessage> newStreamMessages = [];

            var domainEvents = aggregate.GetDomainEvents();

            foreach (var domainEvent in domainEvents)
            {
                string jsonData = JsonConvert.SerializeObject(domainEvent, new JsonSerializerSettings
                {
                    ContractResolver = new AllPropertiesContractResolver()
                });
                var message = new NewEventStoreMessage(
                    domainEvent.Id,
                    MapDomainEventToType(domainEvent),
                    jsonData);
                newStreamMessages.Add(message);
                _appendedChanges.Add(domainEvent);
            }

            return newStreamMessages.ToArray();
        }

        private string MapDomainEventToType(IDomainEvent domainEvent)
        {
            foreach (var key in DomainEventTypeMappings.Dictionary.Keys)
            {
                if (DomainEventTypeMappings.Dictionary[key] == domainEvent.GetType())
                {
                    return key;
                }
            }

            throw new ArgumentException("Invalid Domain Event type", nameof(domainEvent));
        }

        private static string GetStreamId<T>(T aggregate)
            where T : AggregateRoot
        {
            return $"{aggregate.GetType().Name}-{aggregate.Id:N}";
        }

        private static string GetStreamId<T>(AggregateId<T> aggregateId)
            where T : AggregateRoot
            => $"{typeof(T).Name}-{aggregateId.Value:N}";
    }
}