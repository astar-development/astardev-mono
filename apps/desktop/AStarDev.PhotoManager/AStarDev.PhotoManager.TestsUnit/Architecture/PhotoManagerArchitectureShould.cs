using System.Runtime.CompilerServices;
using AStarDev.PhotoManager.Localisation;

namespace AStarDev.PhotoManager.TestsUnit.Architecture;

public sealed class PhotoManagerArchitectureShould
{
    private static readonly string[] Forbidden =
    [
        "AStarDev.CloudSync.Persistence", "AStarDev.CloudSync.SyncEngine", "AStarDev.CloudSync.OneDrive", "AStarDev.CloudSync.Daemon", "AStarDev.CloudSync.Classification",
        "AStarDev.CloudSync.Ports", "AStarDev.CloudSync.UI", "AStarDev.CloudSync.Presentation", "AStarDev.CloudSync.Web"
    ];

    [Fact]
    public void reach_cloudsync_through_ipc_only_and_never_its_database()
    {
        var references = typeof(LocalisationService).Assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? string.Empty).ToList();

        references.ShouldContain("AStarDev.CloudSync.IPC");
        references.ShouldNotContain(reference => Forbidden.Any(forbidden => reference == forbidden || reference.StartsWith(forbidden + ".", StringComparison.Ordinal)));
    }

    [Fact]
    public void keep_the_contracts_free_of_the_app()
        => typeof(Contracts.TagFiles).Assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? string.Empty)
            .Where(name => name.StartsWith("AStarDev", StringComparison.Ordinal) || name.StartsWith("Avalonia", StringComparison.Ordinal)).ShouldBe(["AStarDev.CloudSync.IPC"]);

    [Fact]
    public void never_name_the_cloudsync_database_file()
    {
        var source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "AStarDev.PhotoManager"));
        var files = Directory.EnumerateFiles(source, "*.*", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();

        files.ShouldNotBeEmpty();
        files.Where(file => File.ReadAllText(file).Contains("cloudsync.db", StringComparison.OrdinalIgnoreCase)).ShouldBeEmpty();
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;
}
