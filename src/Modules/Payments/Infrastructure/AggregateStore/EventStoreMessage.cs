namespace CompanyName.MyMeetings.Modules.Payments.Infrastructure.AggregateStore
{
    public sealed class EventStoreMessage
    {
        /// <summary>
        /// Gets the position in the whole store; increases with every appended message.
        /// </summary>
        public long Position { get; init; }

        /// <summary>
        /// Gets the version within the stream; the first message has version 0.
        /// </summary>
        public int StreamVersion { get; init; }

        public Guid Id { get; init; }

        public string Type { get; init; }

        public string JsonData { get; init; }
    }
}
