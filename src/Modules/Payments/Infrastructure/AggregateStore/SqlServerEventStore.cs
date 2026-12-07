using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Transactions;
using CompanyName.MyMeetings.BuildingBlocks.Application.Data;
using Dapper;
using IsolationLevel = System.Transactions.IsolationLevel;

namespace CompanyName.MyMeetings.Modules.Payments.Infrastructure.AggregateStore
{
    /// <summary>
    /// Event store on the payments.Streams and payments.Messages tables. It keeps the schema and the stream id format
    /// of SqlStreamStore.MsSql 1.1 (the library used before), so events it wrote stay readable.
    /// </summary>
    public class SqlServerEventStore
    {
        /// <summary>
        /// The expected version of a stream that does not exist yet.
        /// </summary>
        public const int NoStream = -1;

        // Appends hold this lock until their transaction commits. Positions therefore become visible in increasing
        // order, and a subscriber that reads after its checkpoint never skips an event committed later.
        private const string AppendLockResource = "payments.Messages:append";

        private readonly ISqlConnectionFactory _sqlConnectionFactory;

        public SqlServerEventStore(ISqlConnectionFactory sqlConnectionFactory)
        {
            _sqlConnectionFactory = sqlConnectionFactory;
        }

        /// <summary>
        /// Gets the value stored in payments.Streams.Id, as SqlStreamStore computes it: a GUID is kept as is,
        /// any other stream id becomes the upper-case hex SHA-1 of its UTF-8 bytes.
        /// </summary>
        /// <param name="streamId">The stream id, for example "Subscription-{guid:N}".</param>
        /// <returns>The stored stream id.</returns>
        public static string GetStoredStreamId(string streamId)
        {
            return Guid.TryParse(streamId, out _)
                ? streamId
                : Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(streamId)));
        }

        /// <summary>
        /// Appends messages to a stream if its current version is <paramref name="expectedVersion"/>. Joins the
        /// ambient transaction, if any. Appending messages that the stream already contains does nothing.
        /// </summary>
        /// <param name="streamId">The stream id.</param>
        /// <param name="expectedVersion">The version of the last message in the stream, or <see cref="NoStream"/>.</param>
        /// <param name="messages">The messages to append.</param>
        /// <returns>A task.</returns>
        public async Task AppendToStream(string streamId, int expectedVersion, IReadOnlyCollection<NewEventStoreMessage> messages)
        {
            if (messages.Count == 0)
            {
                return;
            }

            // Joins the ambient transaction (a nested scope must use its isolation level), or starts one.
            using var transaction = new TransactionScope(
                TransactionScopeOption.Required,
                new TransactionOptions { IsolationLevel = Transaction.Current?.IsolationLevel ?? IsolationLevel.ReadCommitted },
                TransactionScopeAsyncFlowOption.Enabled);

            // One connection at a time: a second open connection would promote the ambient transaction to a
            // distributed one, which .NET does not support on Linux.
            using (var connection = _sqlConnectionFactory.CreateNewConnection())
            {
                await AcquireAppendLock(connection);

                var storedStreamId = GetStoredStreamId(streamId);
                var stream = await connection.QuerySingleOrDefaultAsync<StreamRow>(
                    "SELECT [IdInternal], [Version] FROM [payments].[Streams] WHERE [Id] = @Id",
                    new { Id = storedStreamId });

                var currentVersion = stream?.Version ?? NoStream;
                if (currentVersion != expectedVersion)
                {
                    if (stream != null && await ContainsAll(connection, stream.IdInternal, messages))
                    {
                        transaction.Complete();
                        return;
                    }

                    throw new WrongExpectedVersionException(streamId, expectedVersion, currentVersion);
                }

                var streamIdInternal = stream?.IdInternal ?? await connection.ExecuteScalarAsync<int>(
                    "INSERT INTO [payments].[Streams] ([Id], [IdOriginal], [Version], [Position]) VALUES (@Id, @IdOriginal, -1, -1); " +
                    "SELECT CAST(SCOPE_IDENTITY() AS INT);",
                    new { Id = storedStreamId, IdOriginal = streamId });

                var version = currentVersion;
                long position = NoStream;
                foreach (var message in messages)
                {
                    version++;
                    position = await connection.ExecuteScalarAsync<long>(
                        "INSERT INTO [payments].[Messages] ([StreamIdInternal], [StreamVersion], [Id], [Created], [Type], [JsonData], [JsonMetadata]) " +
                        "OUTPUT INSERTED.[Position] " +
                        "VALUES (@StreamIdInternal, @StreamVersion, @Id, @Created, @Type, @JsonData, '')",
                        new
                        {
                            StreamIdInternal = streamIdInternal,
                            StreamVersion = version,
                            message.Id,
                            Created = DateTime.UtcNow,
                            message.Type,
                            message.JsonData
                        });
                }

                await connection.ExecuteAsync(
                    "UPDATE [payments].[Streams] SET [Version] = @Version, [Position] = @Position WHERE [IdInternal] = @IdInternal",
                    new { Version = version, Position = position, IdInternal = streamIdInternal });
            }

            transaction.Complete();
        }

        /// <summary>
        /// Reads all messages of a stream, oldest first.
        /// </summary>
        /// <param name="streamId">The stream id.</param>
        /// <returns>The messages; empty if the stream does not exist.</returns>
        public async Task<IReadOnlyList<EventStoreMessage>> ReadStreamForwards(string streamId)
        {
            using var connection = _sqlConnectionFactory.CreateNewConnection();
            var messages = await connection.QueryAsync<EventStoreMessage>(
                "SELECT [Message].[Position], [Message].[StreamVersion], [Message].[Id], [Message].[Type], [Message].[JsonData] " +
                "FROM [payments].[Messages] AS [Message] " +
                "INNER JOIN [payments].[Streams] AS [Stream] ON [Stream].[IdInternal] = [Message].[StreamIdInternal] " +
                "WHERE [Stream].[Id] = @Id " +
                "ORDER BY [Message].[StreamVersion]",
                new { Id = GetStoredStreamId(streamId) });

            return messages.AsList();
        }

        /// <summary>
        /// Reads messages of all streams in position order.
        /// </summary>
        /// <param name="afterPosition">Read messages after this position; null to read from the start.</param>
        /// <param name="maxCount">The maximum number of messages to read.</param>
        /// <returns>The messages.</returns>
        public async Task<IReadOnlyList<EventStoreMessage>> ReadAllForwards(long? afterPosition, int maxCount)
        {
            using var connection = _sqlConnectionFactory.CreateNewConnection();
            var messages = await connection.QueryAsync<EventStoreMessage>(
                "SELECT TOP (@MaxCount) [Message].[Position], [Message].[StreamVersion], [Message].[Id], [Message].[Type], [Message].[JsonData] " +
                "FROM [payments].[Messages] AS [Message] " +
                "WHERE [Message].[Position] > @AfterPosition " +
                "ORDER BY [Message].[Position]",
                new { MaxCount = maxCount, AfterPosition = afterPosition ?? -1 });

            return messages.AsList();
        }

        private static async Task AcquireAppendLock(IDbConnection connection)
        {
            var result = await connection.ExecuteScalarAsync<int>(
                "DECLARE @Result INT; " +
                "EXEC @Result = sp_getapplock @Resource = @Resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 30000; " +
                "SELECT @Result;",
                new { Resource = AppendLockResource });

            if (result < 0)
            {
                throw new TimeoutException($"Could not acquire the event store append lock (sp_getapplock returned {result}).");
            }
        }

        private static async Task<bool> ContainsAll(IDbConnection connection, int streamIdInternal, IReadOnlyCollection<NewEventStoreMessage> messages)
        {
            var ids = messages.Select(x => x.Id).ToList();
            var found = await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM [payments].[Messages] WHERE [StreamIdInternal] = @StreamIdInternal AND [Id] IN @Ids",
                new { StreamIdInternal = streamIdInternal, Ids = ids });

            return found == ids.Count;
        }

        private sealed class StreamRow
        {
            public int IdInternal { get; init; }

            public int Version { get; init; }
        }
    }
}
