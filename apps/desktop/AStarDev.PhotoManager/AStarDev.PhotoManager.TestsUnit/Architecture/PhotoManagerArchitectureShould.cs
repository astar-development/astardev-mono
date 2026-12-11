using AStarDev.PhotoManager.Localisation;

namespace AStarDev.PhotoManager.TestsUnit.Architecture;

public sealed class PhotoManagerArchitectureShould
{
    private static readonly string[] Forbidden =
    [
        "AStarDev.CloudSync.Persistence", "AStarDev.CloudSync.SyncEngine", "AStarDev.CloudSync.OneDrive", "AStarDev.CloudSync.Daemon", "AStarDev.CloudSync.Classification",
        "AStarDev.CloudSync.Ports", "AStarDev.CloudSync.UI", "AStarDev.CloudSync.Presentation", "AStarDev.CloudSync.Web", "Microsoft.EntityFrameworkCore", "Microsoft.Data.Sqlite"
    ];

    [Fact]
    public void reach_cloudsync_through_ipc_only_and_never_its_database()
    {
        var references = typeof(LocalisationService).Assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? string.Empty).ToList();

        references.ShouldContain("AStarDev.CloudSync.IPC");
        references.ShouldNotContain(reference => Forbidden.Any(forbidden => reference == forbidden || reference.StartsWith(forbidden + ".", StringComparison.Ordinal)));
    }
}
