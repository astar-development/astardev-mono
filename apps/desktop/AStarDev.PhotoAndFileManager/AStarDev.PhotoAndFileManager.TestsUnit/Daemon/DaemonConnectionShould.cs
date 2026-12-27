using AStarDev.PhotoAndFileManager.Daemon;
using Microsoft.Extensions.Configuration;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Daemon;

public sealed class DaemonConnectionShould
{
    [Fact]
    public void use_the_configured_socket_path_first()
        => DaemonConnection.SocketPath(Configuration("/run/test.sock"), "/run/user/1000").ShouldBe("/run/test.sock");

    [Fact]
    public void use_the_cloudsync_socket_under_the_runtime_folder_by_default()
        => DaemonConnection.SocketPath(Configuration(null), "/run/user/1000").ShouldBe("/run/user/1000/astardev-cloudsync/daemon.sock");

    [Fact]
    public void fall_back_to_a_folder_per_user_under_temp_without_a_runtime_folder()
        => DaemonConnection.SocketPath(Configuration(null), " ").ShouldBe(Path.Combine(Path.GetTempPath(), Environment.UserName, "astardev-cloudsync", "daemon.sock"));

    private static IConfiguration Configuration(string? socketPath)
        => new ConfigurationBuilder().AddInMemoryCollection(socketPath is null ? [] : [new KeyValuePair<string, string?>(DaemonConnection.SocketPathKey, socketPath)]).Build();
}
