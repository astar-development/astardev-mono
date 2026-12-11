using AStarDev.AppHost;
using AStarDev.CloudSync.Persistence;

namespace AStarDev.CloudSync.Web.TestsIntegration;

public class IsolatedPathsShould
{
    private static readonly string RunDirectory = Path.Combine(Path.GetTempPath(), "cloudsync-web-tests-guard");
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly string? DataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");

    [Fact]
    public void refuse_the_real_database()
        => Should.Throw<InvalidOperationException>(() => IsolatedPaths.Ensure(DatabaseOptions.DefaultPath(DataHome, Home), Path.Combine(RunDirectory, "telemetry.db"), Path.Combine(RunDirectory, "daemon.sock")));

    [Fact]
    public void refuse_the_real_telemetry_database()
        => Should.Throw<InvalidOperationException>(() => IsolatedPaths.Ensure(Path.Combine(RunDirectory, "cloudsync.db"), TelemetryDatabaseOptions.DefaultPath(DataHome, Home), Path.Combine(RunDirectory, "daemon.sock")));

    [Fact]
    public void refuse_the_real_socket()
        => Should.Throw<InvalidOperationException>(() => IsolatedPaths.Ensure(Path.Combine(RunDirectory, "cloudsync.db"), Path.Combine(RunDirectory, "telemetry.db"), AppHostSettings.DefaultSocketPath()));

    [Fact]
    public void accept_paths_in_a_run_directory()
        => Should.NotThrow(() => IsolatedPaths.Ensure(Path.Combine(RunDirectory, "cloudsync.db"), Path.Combine(RunDirectory, "telemetry.db"), Path.Combine(RunDirectory, "daemon.sock")));
}
