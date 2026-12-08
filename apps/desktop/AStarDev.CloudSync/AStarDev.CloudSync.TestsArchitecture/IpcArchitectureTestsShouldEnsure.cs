namespace AStarDev.CloudSync.TestsArchitecture;

public sealed class IpcArchitectureTestsShouldEnsure
{
    [Fact]
    public void ipc_does_not_depend_on_either_user_interface_the_daemon_or_persistence()
    {
        var result = Types
            .InAssembly(typeof(IPC.IIpcServer).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "AStarDev.CloudSync.UI",
                "AStarDev.CloudSync.Daemon",
                "AStarDev.CloudSync.Persistence",
                "AStarDev.CloudSync.Presentation",
                "AStarDev.CloudSync.Web",
                "Avalonia",
                "Microsoft.AspNetCore")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue();
    }
}
