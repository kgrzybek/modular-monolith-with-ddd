using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CompanyName.MyMeetings.API.Configuration.HealthChecks
{
    internal class SqlServerHealthCheck : IHealthCheck
    {
        private readonly string _connectionString;

        public SqlServerHealthCheck(string connectionString)
        {
            _connectionString = connectionString;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            try
            {
                await using var connection = new SqlConnection(_connectionString);
                await connection.OpenAsync(cancellationToken);

                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT 1";
                await command.ExecuteScalarAsync(cancellationToken);

                return HealthCheckResult.Healthy();
            }
            catch (Exception exception) when (exception is SqlException or InvalidOperationException or ArgumentException)
            {
                // The exception message can contain server details, so only its type is reported.
                return new HealthCheckResult(
                    context.Registration.FailureStatus,
                    $"Database connection failed ({exception.GetType().Name}).");
            }
        }
    }
}
