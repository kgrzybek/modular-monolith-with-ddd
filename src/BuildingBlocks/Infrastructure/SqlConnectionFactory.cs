using System.Data;
using CompanyName.MyMeetings.BuildingBlocks.Application.Data;
using Microsoft.Data.SqlClient;

namespace CompanyName.MyMeetings.BuildingBlocks.Infrastructure
{
    public class SqlConnectionFactory : ISqlConnectionFactory, IDisposable
    {
        private readonly string _connectionString;
        private IDbConnection _connection;

        public SqlConnectionFactory(string connectionString)
        {
            this._connectionString = connectionString;
        }

        public IDbConnection GetOpenConnection()
        {
            if (this._connection == null || this._connection.State != ConnectionState.Open)
            {
                this._connection = CreateConnection(_connectionString);
                this._connection.Open();
            }

            return this._connection;
        }

        public IDbConnection CreateNewConnection()
        {
            var connection = CreateConnection(_connectionString);
            connection.Open();

            return connection;
        }

        public string GetConnectionString()
        {
            return _connectionString;
        }

        public void Dispose()
        {
            if (this._connection != null && this._connection.State == ConnectionState.Open)
            {
                this._connection.Dispose();
            }
        }

        /// <summary>
        /// Creates an unopened connection. Override to use another ADO.NET provider, for example to match a library
        /// whose connections must share a TransactionScope with these ones.
        /// </summary>
        /// <param name="connectionString">The connection string.</param>
        /// <returns>The connection.</returns>
        protected virtual IDbConnection CreateConnection(string connectionString)
        {
            return new SqlConnection(connectionString);
        }
    }
}