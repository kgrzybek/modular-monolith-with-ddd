using System.Data;
using CompanyName.MyMeetings.BuildingBlocks.Infrastructure;

namespace CompanyName.MyMeetings.Modules.Payments.Infrastructure.Configuration.DataAccess
{
    /// <summary>
    /// Uses System.Data.SqlClient, like SqlStreamStore.MsSql 1.1.x. PaymentsUnitOfWork saves the event store and
    /// the outbox in one TransactionScope: with the same provider, the second connection reuses the pooled connection
    /// already enlisted in the transaction. With different providers the transaction would be promoted to a
    /// distributed one, which .NET does not support on Linux.
    /// </summary>
    internal sealed class PaymentsSqlConnectionFactory : SqlConnectionFactory
    {
        public PaymentsSqlConnectionFactory(string connectionString)
            : base(connectionString)
        {
        }

        protected override IDbConnection CreateConnection(string connectionString)
        {
            return new System.Data.SqlClient.SqlConnection(connectionString);
        }
    }
}
