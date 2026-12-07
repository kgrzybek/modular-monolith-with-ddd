namespace CompanyName.MyMeetings.Modules.Payments.Infrastructure.AggregateStore
{
    /// <summary>
    /// The stream changed after the aggregate was loaded: another command appended to it concurrently.
    /// </summary>
    public class WrongExpectedVersionException : Exception
    {
        public WrongExpectedVersionException(string streamId, int expectedVersion, int currentVersion)
            : base($"Append to stream {streamId} failed: expected version {expectedVersion}, current version {currentVersion}.")
        {
            StreamId = streamId;
            ExpectedVersion = expectedVersion;
            CurrentVersion = currentVersion;
        }

        public string StreamId { get; }

        public int ExpectedVersion { get; }

        public int CurrentVersion { get; }
    }
}
