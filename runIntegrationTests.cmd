@ECHO OFF
SETLOCAL
REM Runs all integration tests against a throwaway SQL Server container (Docker required).
REM The NUKE target "RunAllIntegrationTests" does the same and is what CI uses.

SET SQL_PASSWORD=61cD4gE6!
SET ASPNETCORE_MyMeetings_IntegrationTests_ConnectionString=Server=localhost,1439;Database=MyMeetings;User=sa;Password=%SQL_PASSWORD%;Encrypt=False

docker rm --force myMeetings-integration-db >NUL 2>&1
docker run --rm --name myMeetings-integration-db -e "ACCEPT_EULA=Y" -e "MSSQL_SA_PASSWORD=%SQL_PASSWORD%" -e "MSSQL_PID=Express" -p 1439:1433 --health-cmd "/opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P %SQL_PASSWORD% -Q \"SELECT 1\" -b -o /dev/null" --health-interval 5s -d mcr.microsoft.com/mssql/server:2022-latest || GOTO :error

ECHO Waiting for SQL Server to become healthy...
:wait
FOR /f %%s IN ('docker inspect -f "{{.State.Health.Status}}" myMeetings-integration-db') DO SET SQL_STATUS=%%s
IF NOT "%SQL_STATUS%"=="healthy" (
    TIMEOUT /T 2 /NOBREAK >NUL
    GOTO :wait
)

dotnet build src/ --configuration Release || GOTO :error

REM The migrator creates the database and the "app" schema, then applies the migrations.
SET MIGRATOR_CREATE_DATABASE=true
dotnet "src/Database/DatabaseMigrator/bin/Release/net10.0/DatabaseMigrator.dll" "%ASPNETCORE_MyMeetings_IntegrationTests_ConnectionString%" "src/Database/CompanyName.MyMeetings.Database/Scripts/Migrations" || GOTO :error

SET TEST_FAILED=0
dotnet test --configuration Release --no-build --verbosity normal src/Modules/Administration/Tests/IntegrationTests/CompanyName.MyMeetings.Modules.Administration.IntegrationTests.csproj || SET TEST_FAILED=1
dotnet test --configuration Release --no-build --verbosity normal src/Modules/Payments/Tests/IntegrationTests/CompanyName.MyMeetings.Modules.Payments.IntegrationTests.csproj || SET TEST_FAILED=1
dotnet test --configuration Release --no-build --verbosity normal src/Modules/UserAccess/Tests/IntegrationTests/CompanyNames.MyMeetings.Modules.UserAccess.IntegrationTests.csproj || SET TEST_FAILED=1
dotnet test --configuration Release --no-build --verbosity normal src/Modules/Meetings/Tests/IntegrationTests/CompanyName.MyMeetings.Modules.Meetings.IntegrationTests.csproj || SET TEST_FAILED=1
dotnet test --configuration Release --no-build --verbosity normal src/Tests/IntegrationTests/CompanyName.MyMeetings.IntegrationTests.csproj || SET TEST_FAILED=1

docker stop myMeetings-integration-db >NUL
EXIT /B %TEST_FAILED%

:error
ECHO Integration test setup failed.
docker stop myMeetings-integration-db >NUL 2>&1
EXIT /B 1
