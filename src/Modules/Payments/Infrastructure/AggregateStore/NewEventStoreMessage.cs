namespace CompanyName.MyMeetings.Modules.Payments.Infrastructure.AggregateStore
{
    public sealed class NewEventStoreMessage
    {
        public NewEventStoreMessage(Guid id, string type, string jsonData)
        {
            Id = id;
            Type = type;
            JsonData = jsonData;
        }

        public Guid Id { get; }

        public string Type { get; }

        public string JsonData { get; }
    }
}
