using System;
using System.Linq;
using Nuke.Common;
using Nuke.Common.IO;
using Nuke.Common.Tooling;
using Nuke.Common.Tools.Docker;
using Nuke.Common.Tools.DotNet;
using Utils;
using static Nuke.Common.Tools.DotNet.DotNetTasks;

public partial class Build
{
    static AbsolutePath WorkingDirectory => RootDirectory / ".nuke-working-directory";

    static AbsolutePath OutputDirectory => WorkingDirectory / "output";

    static AbsolutePath OutputDbUbMigratorBuildDirectory => OutputDirectory / "dbUpMigrator";

    static AbsolutePath DatabaseDirectory =>
        RootDirectory / "src" / "Database" / "CompanyName.MyMeetings.Database" / "Scripts";

    const string SqlServerContainerName = "sql-server-db";

    // Keep in sync with docker-compose.yml.
    const string SqlServerImage = "mcr.microsoft.com/mssql/server:2022-latest";

    const string SqlServerPassword = "123qwe!@#QWE";

    const string SqlServerUser = "sa";

    const string SqlServerPort = "1401";

    [Parameter("Keep the SQL Server container running after the integration tests - Default is 'false'")]
    readonly bool KeepSqlServer;

    Target RemoveSqlServerContainer => _ => _
        .Executes(() =>
        {
            // Removes a container left behind by an earlier, interrupted run. Fails silently if there is none.
            DockerTasks.DockerRm(s => s
                .AddContainers(SqlServerContainerName)
                .EnableForce()
                .SetProcessExitHandler(_ => { }));
        });

    Target PrepareSqlServer => _ => _
        .DependsOn(RemoveSqlServerContainer)
        .Executes(() =>
        {
            DockerTasks.DockerRun(s => s
                .EnableRm()
                .SetName(SqlServerContainerName)
                .SetImage(SqlServerImage)
                .SetEnv(
                    $"MSSQL_SA_PASSWORD={SqlServerPassword}",
                    "ACCEPT_EULA=Y",
                    "MSSQL_PID=Express")
                .SetPublish($"{SqlServerPort}:1433")
                .EnableDetach());

            SqlReadinessChecker.WaitForSqlSever(
                $"Server=127.0.0.1,{SqlServerPort};Database=master;User={SqlServerUser};Password={SqlServerPassword};Encrypt=False;");
        });

    Target StopSqlServer => _ => _
        .AssuredAfterFailure()
        .OnlyWhenStatic(() => !KeepSqlServer)
        .Executes(() =>
        {
            DockerTasks.DockerStop(s => s
                .AddContainers(SqlServerContainerName)
                .SetProcessExitHandler(_ => { }));
        });

    Target CompileDbUpMigratorForIntegrationTests => _ => _
        .DependsOn(Clean, PrepareSqlServer)
        .Executes(() =>
        {
            var dbUpMigratorProject = Solution.GetAllProjects("DatabaseMigrator").First();
            DotNetBuild(s => s
                .SetProjectFile(dbUpMigratorProject)
                .SetConfiguration(Configuration)
                .SetOutputDirectory(OutputDbUbMigratorBuildDirectory)
            );
        });

    AbsolutePath DbUpMigratorPath => OutputDbUbMigratorBuildDirectory / "DatabaseMigrator.dll";

    readonly string MyMeetingsDatabaseConnectionString = $"Server=127.0.0.1,{SqlServerPort};Database=MyMeetings;User={SqlServerUser};Password={SqlServerPassword};Encrypt=False;";

    Target RunDatabaseMigrations => _ => _
        .DependsOn(CompileDbUpMigratorForIntegrationTests)
        .Executes(() =>
        {
            AbsolutePath migrationsPath = DatabaseDirectory / "Migrations";

            // The migrator creates the MyMeetings database and the "app" schema before running the migrations.
            Environment.SetEnvironmentVariable("MIGRATOR_CREATE_DATABASE", "true");

            DotNet($"{DbUpMigratorPath} {MyMeetingsDatabaseConnectionString} {migrationsPath}");
        });

    const string MeetingsModuleIntegrationTestsAssemblyName = "CompanyName.MyMeetings.Modules.Meetings.IntegrationTests";

    Target BuildMeetingsModuleIntegrationTests => _ => _
        .DependsOn(RunDatabaseMigrations)
        .Executes(() =>
        {
            var integrationTest = Solution.GetAllProjects(MeetingsModuleIntegrationTestsAssemblyName).First();

            DotNetBuild(s => s
                .SetProjectFile(integrationTest)
                .DisableNoRestore());
        });

    const string MyMeetingsDatabaseEnvName = "ASPNETCORE_MyMeetings_IntegrationTests_ConnectionString";

    Target RunMeetingsModuleIntegrationTests => _ => _
        .DependsOn(BuildMeetingsModuleIntegrationTests)
        .Executes(() =>
        {
            var integrationTest = Solution.GetAllProjects(MeetingsModuleIntegrationTestsAssemblyName).First();
            Environment.SetEnvironmentVariable(
                MyMeetingsDatabaseEnvName,
                MyMeetingsDatabaseConnectionString);

            DotNetTest(s => s
                .EnableNoBuild()
                .SetProjectFile(integrationTest));
        });

    const string AdministrationModuleIntegrationTestsAssemblyName = "CompanyName.MyMeetings.Modules.Administration.IntegrationTests";

    Target BuildAdministrationModuleIntegrationTests => _ => _
        .DependsOn(RunDatabaseMigrations)
        .Executes(() =>
        {
            var integrationTest = Solution.GetAllProjects(AdministrationModuleIntegrationTestsAssemblyName).First();

            DotNetBuild(s => s
                .SetProjectFile(integrationTest)
                .DisableNoRestore());
        });

    Target RunAdministrationModuleIntegrationTests => _ => _
        .DependsOn(BuildAdministrationModuleIntegrationTests)
        .Executes(() =>
        {
            var integrationTest = Solution.GetAllProjects(AdministrationModuleIntegrationTestsAssemblyName).First();
            Environment.SetEnvironmentVariable(
                MyMeetingsDatabaseEnvName,
                MyMeetingsDatabaseConnectionString);

            DotNetTest(s => s
                .EnableNoBuild()
                .SetProjectFile(integrationTest));
        });

    const string UserAccessModuleIntegrationTestsAssemblyName = "CompanyNames.MyMeetings.Modules.UserAccess.IntegrationTests";

    Target BuildUserAccessModuleIntegrationTests => _ => _
        .DependsOn(RunDatabaseMigrations)
        .Executes(() =>
        {
            var integrationTest = Solution.GetAllProjects(UserAccessModuleIntegrationTestsAssemblyName).First();

            DotNetBuild(s => s
                .SetProjectFile(integrationTest)
                .DisableNoRestore());
        });

    Target RunUserAccessModuleIntegrationTests => _ => _
        .DependsOn(BuildUserAccessModuleIntegrationTests)
        .Executes(() =>
        {
            var integrationTest = Solution.GetAllProjects(UserAccessModuleIntegrationTestsAssemblyName).First();
            Environment.SetEnvironmentVariable(
                MyMeetingsDatabaseEnvName,
                MyMeetingsDatabaseConnectionString);

            DotNetTest(s => s
                .EnableNoBuild()
                .SetProjectFile(integrationTest));
        });

    const string RegistrationsModuleIntegrationTestsAssemblyName = "CompanyNames.MyMeetings.Modules.Registrations.IntegrationTests";

    Target BuildRegistrationsModuleIntegrationTests => _ => _
        .DependsOn(RunDatabaseMigrations)
        .Executes(() =>
        {
            var integrationTest = Solution.GetAllProjects(RegistrationsModuleIntegrationTestsAssemblyName).First();

            DotNetBuild(s => s
                .SetProjectFile(integrationTest)
                .DisableNoRestore());
        });

    Target RunRegistrationsModuleIntegrationTests => _ => _
        .DependsOn(BuildRegistrationsModuleIntegrationTests)
        .Executes(() =>
        {
            var integrationTest = Solution.GetAllProjects(RegistrationsModuleIntegrationTestsAssemblyName).First();
            Environment.SetEnvironmentVariable(
                MyMeetingsDatabaseEnvName,
                MyMeetingsDatabaseConnectionString);

            DotNetTest(s => s
                .EnableNoBuild()
                .SetProjectFile(integrationTest));
        });

    const string PaymentsModuleIntegrationTestsAssemblyName = "CompanyName.MyMeetings.Modules.Payments.IntegrationTests";

    Target BuildPaymentsModuleIntegrationTests => _ => _
        .DependsOn(RunDatabaseMigrations)
        .Executes(() =>
        {
            var integrationTest = Solution.GetAllProjects(PaymentsModuleIntegrationTestsAssemblyName).First();

            DotNetBuild(s => s
                .SetProjectFile(integrationTest)
                .DisableNoRestore());
        });

    Target RunPaymentsModuleIntegrationTests => _ => _
        .DependsOn(BuildPaymentsModuleIntegrationTests)
        .Executes(() =>
        {
            var integrationTest = Solution.GetAllProjects(PaymentsModuleIntegrationTestsAssemblyName).First();
            Environment.SetEnvironmentVariable(
                MyMeetingsDatabaseEnvName,
                MyMeetingsDatabaseConnectionString);

            DotNetTest(s => s
                .EnableNoBuild()
                .SetProjectFile(integrationTest));
        });

    const string SystemIntegrationTestsAssemblyName = "CompanyName.MyMeetings.IntegrationTests";

    Target BuildSystemIntegrationTests => _ => _
        .DependsOn(RunDatabaseMigrations)
        .Executes(() =>
        {
            var integrationTest = Solution.GetAllProjects(SystemIntegrationTestsAssemblyName).First();

            DotNetBuild(s => s
                .SetProjectFile(integrationTest)
                .DisableNoRestore());
        });

    Target RunSystemIntegrationTests => _ => _
        .DependsOn(BuildSystemIntegrationTests)
        .Executes(() =>
        {
            var integrationTest = Solution.GetAllProjects(SystemIntegrationTestsAssemblyName).First();
            Environment.SetEnvironmentVariable(
                MyMeetingsDatabaseEnvName,
                MyMeetingsDatabaseConnectionString);

            DotNetTest(s => s
                .EnableNoBuild()
                .SetProjectFile(integrationTest));
        });

    Target RunAllIntegrationTests => _ => _
        .DependsOn(
            RunAdministrationModuleIntegrationTests,
            RunMeetingsModuleIntegrationTests,
            RunPaymentsModuleIntegrationTests,
            RunRegistrationsModuleIntegrationTests,
            RunUserAccessModuleIntegrationTests,
            RunSystemIntegrationTests)
        .Triggers(StopSqlServer)
        .Executes(() =>
        {

        });
}