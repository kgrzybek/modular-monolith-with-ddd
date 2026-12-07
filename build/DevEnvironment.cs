using Nuke.Common;
using Nuke.Common.Tools.Docker;

public partial class Build
{
    /// Starts SQL Server, applies the database migrations and runs the API (http://localhost:5000) using docker-compose.yml.
    /// Waits until the database is healthy and the migrator has finished.
    Target DevUp => _ => _
        .Executes(() =>
        {
            DockerTasks.Docker("compose up --build --detach --wait", RootDirectory);
        });

    /// Stops and removes the docker-compose.yml containers. The database is not persisted between runs.
    Target DevDown => _ => _
        .Executes(() =>
        {
            DockerTasks.Docker("compose down", RootDirectory);
        });
}
