using System.Transactions;
using CompanyName.MyMeetings.BuildingBlocks.Infrastructure;
using CompanyName.MyMeetings.BuildingBlocks.IntegrationTests;
using CompanyName.MyMeetings.Modules.Payments.Infrastructure.AggregateStore;
using Dapper;
using Microsoft.Data.SqlClient;
using NUnit.Framework;

namespace CompanyName.MyMeetings.Modules.Payments.IntegrationTests.EventStore
{
    /// <summary>
    /// The event store replaced SqlStreamStore.MsSql 1.1.3 on the same tables, so it must read what that library
    /// wrote and keep its append and ordering guarantees. The Payments module is not started here, so no
    /// projector consumes these test events.
    /// </summary>
    [TestFixture]
    [NonParallelizable]
    public class SqlServerEventStoreTests
    {
        private string _connectionString;

        private SqlServerEventStore _eventStore;

        [SetUp]
        public async Task BeforeEachTest()
        {
            _connectionString = EnvironmentVariablesProvider.GetVariable("ASPNETCORE_MyMeetings_IntegrationTests_ConnectionString")
                ?? throw new InvalidOperationException("Define ASPNETCORE_MyMeetings_IntegrationTests_ConnectionString.");

            await using var connection = new SqlConnection(_connectionString);
            await connection.ExecuteAsync(
                "DELETE FROM [payments].[Messages] " +
                "DBCC CHECKIDENT ('payments.Messages', RESEED, 0) " +
                "DELETE FROM [payments].[Streams] " +
                "DBCC CHECKIDENT ('payments.Streams', RESEED, 0)");

            _eventStore = new SqlServerEventStore(new SqlConnectionFactory(_connectionString));
        }

        [TestCase("PriceListItem-0123456789abcdef0123456789abcdef", "5965FAEAED88380EBCE7BEAAF17842C76044F9E9")]
        [TestCase("short", "A0F4EA7D91495DF92BBAC2E2149DFB850FE81396")]
        [TestCase("4f1c5a63-34a3-4f0b-9b44-1d0b4ddc1c11", "4f1c5a63-34a3-4f0b-9b44-1d0b4ddc1c11")]
        public void StoredStreamId_IsTheOneSqlStreamStoreComputed(string streamId, string storedBySqlStreamStore)
        {
            // Expected values were produced by SqlStreamStore.MsSql 1.1.3 (StreamIdInfo).
            Assert.That(SqlServerEventStore.GetStoredStreamId(streamId), Is.EqualTo(storedBySqlStreamStore));
        }

        [Test]
        public async Task ReadsAStream_WrittenBySqlStreamStore()
        {
            // Rows as SqlStreamStore.MsSql 1.1.3 wrote them: hashed Id, JsonMetadata '', stream Version/Position.
            const string streamId = "PriceListItem-0123456789abcdef0123456789abcdef";
            await using (var connection = new SqlConnection(_connectionString))
            {
                await connection.ExecuteAsync(
                    "INSERT INTO [payments].[Streams] ([Id], [IdOriginal], [Version], [Position]) " +
                    "VALUES ('5965FAEAED88380EBCE7BEAAF17842C76044F9E9', @StreamId, 1, 2); " +
                    "INSERT INTO [payments].[Messages] ([StreamIdInternal], [StreamVersion], [Id], [Created], [Type], [JsonData], [JsonMetadata]) VALUES " +
                    "(1, 0, NEWID(), SYSUTCDATETIME(), 'PriceListItemCreated', '{\"n\":0}', ''), " +
                    "(1, 1, NEWID(), SYSUTCDATETIME(), 'PriceListItemActivated', '{\"n\":1}', '')",
                    new { StreamId = streamId });
            }

            var messages = await _eventStore.ReadStreamForwards(streamId);

            Assert.That(messages.Select(x => x.Type), Is.EqualTo(new[] { "PriceListItemCreated", "PriceListItemActivated" }));
            Assert.That(messages.Select(x => x.JsonData), Is.EqualTo(new[] { "{\"n\":0}", "{\"n\":1}" }));

            await _eventStore.AppendToStream(streamId, expectedVersion: 1, [Message("PriceListItemDeactivated")]);
            Assert.That((await _eventStore.ReadStreamForwards(streamId)).Select(x => x.StreamVersion), Is.EqualTo(new[] { 0, 1, 2 }));
        }

        [Test]
        public async Task AppendedMessages_AreReadBackInOrder_AndTheStreamRowIsUpdated()
        {
            await _eventStore.AppendToStream("Subscription-a", SqlServerEventStore.NoStream, [Message("A0"), Message("A1")]);
            await _eventStore.AppendToStream("Subscription-a", expectedVersion: 1, [Message("A2")]);

            var messages = await _eventStore.ReadStreamForwards("Subscription-a");

            Assert.That(messages.Select(x => x.Type), Is.EqualTo(new[] { "A0", "A1", "A2" }));
            Assert.That(messages.Select(x => x.StreamVersion), Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(messages.Select(x => x.Position), Is.Ordered.Ascending);

            await using var connection = new SqlConnection(_connectionString);
            var stream = await connection.QuerySingleAsync<(string IdOriginal, int Version, long Position)>(
                "SELECT [IdOriginal], [Version], [Position] FROM [payments].[Streams] WHERE [Id] = @Id",
                new { Id = SqlServerEventStore.GetStoredStreamId("Subscription-a") });
            Assert.That(stream, Is.EqualTo(("Subscription-a", 2, messages[^1].Position)));
        }

        [Test]
        public async Task UnknownStream_ReadsAsEmpty()
        {
            Assert.That(await _eventStore.ReadStreamForwards("Subscription-missing"), Is.Empty);
        }

        [TestCase(SqlServerEventStore.NoStream)]
        [TestCase(0)]
        [TestCase(2)]
        public async Task Append_WithWrongExpectedVersion_FailsAndWritesNothing(int expectedVersion)
        {
            await _eventStore.AppendToStream("Subscription-a", SqlServerEventStore.NoStream, [Message("A0"), Message("A1")]);

            Assert.ThrowsAsync<WrongExpectedVersionException>(
                () => _eventStore.AppendToStream("Subscription-a", expectedVersion, [Message("Concurrent")]));

            Assert.That((await _eventStore.ReadStreamForwards("Subscription-a")).Count, Is.EqualTo(2));
        }

        [Test]
        public async Task Append_ToANewStream_WithAVersion_Fails()
        {
            Assert.ThrowsAsync<WrongExpectedVersionException>(
                () => _eventStore.AppendToStream("Subscription-new", expectedVersion: 0, [Message("A0")]));

            Assert.That(await _eventStore.ReadStreamForwards("Subscription-new"), Is.Empty);
        }

        [Test]
        public async Task AppendingTheSameMessagesAgain_DoesNothing()
        {
            NewEventStoreMessage[] messages = [Message("A0"), Message("A1")];
            await _eventStore.AppendToStream("Subscription-a", SqlServerEventStore.NoStream, messages);

            await _eventStore.AppendToStream("Subscription-a", SqlServerEventStore.NoStream, messages);

            Assert.That((await _eventStore.ReadStreamForwards("Subscription-a")).Count, Is.EqualTo(2));
        }

        [Test]
        public async Task Append_IsRolledBack_WithTheAmbientTransaction()
        {
            using (Scope(IsolationLevel.ReadCommitted))
            {
                await _eventStore.AppendToStream("Subscription-a", SqlServerEventStore.NoStream, [Message("A0")]);
            }

            Assert.That(await _eventStore.ReadStreamForwards("Subscription-a"), Is.Empty);
        }

        [Test]
        public async Task ReadAll_ReturnsMessagesOfAllStreams_AfterThePosition_InPositionOrder()
        {
            await _eventStore.AppendToStream("Subscription-a", SqlServerEventStore.NoStream, [Message("A0")]);
            await _eventStore.AppendToStream("Subscription-b", SqlServerEventStore.NoStream, [Message("B0"), Message("B1")]);
            await _eventStore.AppendToStream("Subscription-a", expectedVersion: 0, [Message("A1")]);

            var all = await _eventStore.ReadAllForwards(afterPosition: null, maxCount: 100);
            Assert.That(all.Select(x => x.Type), Is.EqualTo(new[] { "A0", "B0", "B1", "A1" }));

            var page = await _eventStore.ReadAllForwards(afterPosition: all[0].Position, maxCount: 2);
            Assert.That(page.Select(x => x.Type), Is.EqualTo(new[] { "B0", "B1" }));
        }

        [Test]
        public async Task ConcurrentAppend_WaitsForTheEarlierTransaction_SoPositionsCommitInOrder()
        {
            // A subscriber reading after its checkpoint would skip an event whose lower position committed later.
            // With row versioning (READ_COMMITTED_SNAPSHOT, the Azure SQL default) nothing else makes appends wait for
            // each other; snapshot isolation reads the same way, so these transactions use it.
            await using (var connection = new SqlConnection(_connectionString))
            {
                await connection.ExecuteAsync("ALTER DATABASE CURRENT SET ALLOW_SNAPSHOT_ISOLATION ON");
            }

            var firstAppended = new TaskCompletionSource();
            var releaseFirst = new TaskCompletionSource();

            var first = Task.Run(async () =>
            {
                using var transaction = Scope(IsolationLevel.Snapshot);
                try
                {
                    await _eventStore.AppendToStream("Subscription-a", SqlServerEventStore.NoStream, [Message("First")]);
                    firstAppended.SetResult();
                }
                catch (Exception exception)
                {
                    firstAppended.SetException(exception);
                    throw;
                }

                await releaseFirst.Task;
                transaction.Complete();
            });

            await firstAppended.Task.WaitAsync(TimeSpan.FromSeconds(30));
            var second = Task.Run(async () =>
            {
                using var transaction = Scope(IsolationLevel.Snapshot);
                await _eventStore.AppendToStream("Subscription-b", SqlServerEventStore.NoStream, [Message("Second")]);
                transaction.Complete();
            });

            bool secondFinishedFirst;
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1));
                secondFinishedFirst = second.IsCompleted;
            }
            finally
            {
                releaseFirst.SetResult();
                await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(30));
            }

            Assert.That(secondFinishedFirst, Is.False, "The second append must wait until the first transaction ends");

            var all = await _eventStore.ReadAllForwards(afterPosition: null, maxCount: 100);
            Assert.That(all.Select(x => x.Type), Is.EqualTo(new[] { "First", "Second" }));
        }

        private static TransactionScope Scope(IsolationLevel isolationLevel) => new(
            TransactionScopeOption.Required,
            new TransactionOptions { IsolationLevel = isolationLevel },
            TransactionScopeAsyncFlowOption.Enabled);

        private static NewEventStoreMessage Message(string type) => new(Guid.NewGuid(), type, $"{{\"type\":\"{type}\"}}");
    }
}
