using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Ai;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Ai;

public sealed class ModelStoreShould : IDisposable
{
    private static readonly byte[] Content = [.. Enumerable.Range(0, 3_000_000).Select(index => (byte)(index * 7))];

    private readonly string folder = Directory.CreateTempSubdirectory("model-store-").FullName;
    private readonly FakeModelServer server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void keep_the_models_under_the_data_home()
    {
        ModelStore.DefaultFolder("/data", "/home/ada").ShouldBe(Path.Combine("/data", "astardev-photomanager", "models"));
        ModelStore.DefaultFolder(" ", "/home/ada").ShouldBe(Path.Combine("/home/ada", ".local", "share", "astardev-photomanager", "models"));
    }

    [Fact]
    public async Task download_a_model_once_check_it_and_keep_it_under_its_version()
    {
        var model = server.Serve("tiny", Content);
        var store = Store();

        var first = await store.EnsureAsync(model, Token);
        var second = await store.EnsureAsync(model, Token);

        var path = Path.Combine(folder, "v1", "tiny.onnx");
        (first, second).ShouldBe((new Ok<string, string>(path), new Ok<string, string>(path)));
        File.ReadAllBytes(path).ShouldBe(Content);
        server.Requests.Count.ShouldBe(1);
        (store.IsDownloaded(model), store.Received(model)).ShouldBe((true, Content.Length));
    }

    [Fact]
    public async Task delete_a_download_that_does_not_match_its_checksum_and_say_so()
    {
        var model = server.Serve("tiny", Content, sha256: new string('0', 64));
        var store = Store();
        var progress = new List<ModelDownload>();
        store.Progress += progress.Add;

        var outcome = await store.EnsureAsync(model, Token);

        outcome.ShouldBe(new Fail<string, string>("tiny did not match its checksum, so it was deleted; it is downloaded again next time."));
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ShouldBeEmpty();
        (store.IsDownloaded(model), store.Received(model)).ShouldBe((false, 0));
        progress[^1].ShouldBe(new ModelDownload(model, 0, "tiny did not match its checksum, so it was deleted; it is downloaded again next time."));
    }

    [Fact]
    public async Task carry_on_an_unfinished_download_from_where_it_stopped()
    {
        var model = server.Serve("tiny", Content);
        var store = Store();
        var part = store.PathOf(model) + ".part";
        _ = Directory.CreateDirectory(Path.GetDirectoryName(part)!);
        File.WriteAllBytes(part, Content[..1_000_000]);
        store.Received(model).ShouldBe(1_000_000);

        var outcome = await store.EnsureAsync(model, Token);

        outcome.ShouldBeOfType<Ok<string, string>>();
        server.Requests.Single().Headers.Range!.Ranges.Single().From.ShouldBe(1_000_000);
        File.ReadAllBytes(store.PathOf(model)).ShouldBe(Content);
        File.Exists(part).ShouldBeFalse();
    }

    [Fact]
    public async Task keep_what_it_has_and_say_why_when_offline()
    {
        var model = server.Serve("tiny", Content);
        var store = Store();
        var part = store.PathOf(model) + ".part";
        _ = Directory.CreateDirectory(Path.GetDirectoryName(part)!);
        File.WriteAllBytes(part, Content[..1_000]);
        server.Offline = true;

        var outcome = await store.EnsureAsync(model, Token);

        outcome.ShouldBe(new Fail<string, string>(
            "tiny could not be downloaded (Name or service not known). Check the internet connection; the download carries on from where it stopped."));
        new FileInfo(part).Length.ShouldBe(1_000);
    }

    [Fact]
    public async Task report_progress_as_it_downloads()
    {
        var model = server.Serve("tiny", Content);
        var store = Store();
        var progress = new List<ModelDownload>();
        store.Progress += progress.Add;

        _ = await store.EnsureAsync(model, Token);

        progress.Count.ShouldBeGreaterThan(2);
        progress.Select(download => download.Received).ShouldBeInOrder();
        progress[^1].ShouldBe(new ModelDownload(model, Content.Length));
        progress[^1].Complete.ShouldBeTrue();
    }

    [Fact]
    public void list_every_model_with_a_pinned_source_a_checksum_and_a_licence()
    {
        AiModels.All.ShouldAllBe(model => model.Source.Scheme == "https" && model.Sha256.Length == 64 && model.Size > 0 && model.Licence.Length > 0);
        AiModels.All.Select(model => Path.Combine(model.Version, model.FileName)).ShouldBeUnique();
        AiModels.All.Select(model => model.Licence).Distinct().Order().ShouldBe(["Apache-2.0", "MIT"]);
    }

    public void Dispose() => Directory.Delete(folder, true);

    private ModelStore Store() => new(folder, server.Client(), NullLogger<ModelStore>.Instance);
}
