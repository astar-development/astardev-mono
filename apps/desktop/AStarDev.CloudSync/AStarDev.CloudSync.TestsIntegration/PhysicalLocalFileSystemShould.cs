using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.TestsIntegration;

public sealed class PhysicalLocalFileSystemShould : IDisposable
{
    private const string Sentinel = "sentinel.txt";

    private readonly string root = Directory.CreateTempSubdirectory("cloudsync-watch-").FullName;
    private readonly PhysicalLocalFileSystem fileSystem = new(new UnixLocalIdentityReader());
    private readonly List<string> touched = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public async Task report_a_download_only_at_its_final_path()
    {
        // A folder made after watching starts can miss its first events on Linux; the observer covers that by scanning the touched folder, which is not what this test is about.
        _ = Directory.CreateDirectory(Path.Combine(root, "docs"));
        using var watching = Watch();

        await new PhysicalLocalFileStore(new UnixLocalIdentityReader()).WriteAsync(root, new RelativePath("docs/report.bin"), new MemoryStream(new byte[1024 * 1024]), DateTimeOffset.UtcNow, Token);
        await SettleAsync();

        Touches().ShouldContain("docs/report.bin");
        Touches().ShouldNotContain(path => path.EndsWith(PhysicalLocalFileStore.TemporarySuffix, StringComparison.Ordinal));
    }

    [Fact]
    public async Task report_a_file_the_user_edits_in_place()
    {
        await File.WriteAllTextAsync(Path.Combine(root, "notes.txt"), "first", Token);
        using var watching = Watch();

        await File.AppendAllTextAsync(Path.Combine(root, "notes.txt"), " second", Token);
        await SettleAsync();

        Touches().ShouldContain("notes.txt");
    }

    [Fact]
    public async Task leave_a_download_in_progress_out_of_the_listing()
    {
        await File.WriteAllTextAsync(Path.Combine(root, "kept.txt"), "kept", Token);
        await File.WriteAllTextAsync(Path.Combine(root, $".0123456789abcdef0123456789abcdef{PhysicalLocalFileStore.TemporarySuffix}"), "partial", Token);

        var listed = await fileSystem.ListFilesAsync(root, default, Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<LocalFile>, LocalObservationError>>().Value.Select(file => file.Path.Value).ShouldBe(["kept.txt"]);
    }

    private IDisposable Watch() => fileSystem.Watch(root, Record).ShouldBeOfType<Ok<IDisposable, LocalObservationError>>().Value;

    private void Record(LocalFileEvent fileEvent)
    {
        lock (touched)
            if (fileEvent.Value is Touched path) touched.Add(path.Path.Value);
    }

    private List<string> Touches()
    {
        lock (touched) return [.. touched];
    }

    private async Task SettleAsync()
    {
        await File.WriteAllTextAsync(Path.Combine(root, Sentinel), "done", Token);
        while (!Touches().Contains(Sentinel)) await Task.Delay(20, Token);
    }
}
