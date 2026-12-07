using DbUp;
using DbUp.ScriptProviders;
using Microsoft.Data.SqlClient;
using Serilog;
using Serilog.Formatting.Compact;

namespace DatabaseMigrator
{
    public class Program
    {
        private const string ConnectionStringVariable = "MIGRATOR_CONNECTION_STRING";

        private const string ScriptsPathVariable = "MIGRATOR_SCRIPTS_PATH";

        private const string CreateDatabaseVariable = "MIGRATOR_CREATE_DATABASE";

        private const string JournalSchema = "app";

        public static int Main(string[] args)
        {
            var logsPath = Path.Combine("logs", "migration-logs");

            ILogger logger = new LoggerConfiguration()
                .WriteTo.Console()
                .WriteTo.File(new CompactJsonFormatter(), logsPath)
                .CreateLogger();

            logger.Information("Logger configured. Starting migration...");

            // Arguments take precedence; environment variables allow running in containers without a command override.
            var connectionString = args.Length == 2 ? args[0] : Environment.GetEnvironmentVariable(ConnectionStringVariable);
            var scriptsPath = args.Length == 2 ? args[1] : Environment.GetEnvironmentVariable(ScriptsPathVariable);

            if ((args.Length != 0 && args.Length != 2) || string.IsNullOrWhiteSpace(connectionString) || string.IsNullOrWhiteSpace(scriptsPath))
            {
                logger.Error(
                    "Invalid arguments. Execution: DatabaseMigrator [connectionString] [pathToScripts], or set {ConnectionStringVariable} and {ScriptsPathVariable}.",
                    ConnectionStringVariable,
                    ScriptsPathVariable);

                logger.Information("Migration stopped");

                return -1;
            }

            if (!Directory.Exists(scriptsPath))
            {
                logger.Information($"Directory {scriptsPath} does not exist");

                return -1;
            }

            var serilogUpgradeLog = new SerilogUpgradeLog(logger);

            try
            {
                if (string.Equals(Environment.GetEnvironmentVariable(CreateDatabaseVariable), "true", StringComparison.OrdinalIgnoreCase))
                {
                    // Opt-in: needs permission to query and create databases on the server.
                    EnsureDatabase.For.SqlDatabase(connectionString, serilogUpgradeLog);
                }

                EnsureJournalSchema(connectionString, logger);
            }
            catch (SqlException exception)
            {
                logger.Error(exception, "Database preparation failed");

                return -1;
            }

            var upgrader =
                DeployChanges.To
                    .SqlDatabase(connectionString)
                    .WithScriptsFromFileSystem(scriptsPath, new FileSystemScriptOptions
                    {
                        IncludeSubDirectories = true
                    })
                    .LogTo(serilogUpgradeLog)
                    .JournalToSqlTable(JournalSchema, "MigrationsJournal")
                    .Build();

            var result = upgrader.PerformUpgrade();

            if (!result.Successful)
            {
                logger.Information("Migration failed");

                return -1;
            }

            logger.Information("Migration successful");

            return 0;
        }

        /// <summary>
        /// The migrations journal lives in the "app" schema, which the migration scripts do not create.
        /// </summary>
        private static void EnsureJournalSchema(string connectionString, ILogger logger)
        {
            using var connection = new SqlConnection(connectionString);
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText =
                $"IF SCHEMA_ID(N'{JournalSchema}') IS NULL EXEC(N'CREATE SCHEMA [{JournalSchema}] AUTHORIZATION [dbo]');";
            command.ExecuteNonQuery();

            logger.Information("Schema {Schema} is present", JournalSchema);
        }
    }
}
