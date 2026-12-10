using AStarDev.AppHost;
using AStarDev.CloudSync.Persistence;

namespace AStarDev.CloudSync.Web.TestsIntegration;

/// <summary>Stops the tests from starting the AppHost on the user's real databases or daemon socket.</summary>
internal static class IsolatedPaths
{
    /// <summary>Throws when any path is one a real daemon uses by default.</summary>
    /// <param name="databasePath">The sync database the daemon will open.</param>
    /// <param name="telemetryDatabasePath">The telemetry database the daemon will write.</param>
    /// <param name="socketPath">The socket the daemon will bind.</param>
    public static void Ensure(string databasePath, string telemetryDatabasePath, string socketPath)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");

        Refuse(databasePath, DatabaseOptions.DefaultPath(dataHome, home), "database");
        Refuse(telemetryDatabasePath, TelemetryDatabaseOptions.DefaultPath(dataHome, home), "telemetry database");
        Refuse(socketPath, AppHostSettings.DefaultSocketPath(), "daemon socket");
    }

    private static void Refuse(string path, string realPath, string name)
    {
        if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(realPath), StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Refusing to run the web tests on the real {name} at {realPath}.");
        }
    }
}
