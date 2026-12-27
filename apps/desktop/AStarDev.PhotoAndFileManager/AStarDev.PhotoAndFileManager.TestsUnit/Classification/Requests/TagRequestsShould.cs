using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Classification.Requests;
using AStarDev.PhotoAndFileManager.Contracts;
using AStarDev.PhotoAndFileManager.Daemon;
using AStarDev.PhotoAndFileManager.TestsUnit.Daemon;
using Microsoft.Extensions.Logging.Abstractions;
using static AStarDev.PhotoAndFileManager.TestsUnit.Classification.ClassificationFixture;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification.Requests;

/// <summary>Every request goes over a real socket.</summary>
public sealed class TagRequestsShould : IAsyncLifetime
{
    private readonly ClassificationFixture fixture = new();
    private readonly FakeDaemon daemon = new();
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("tag-requests-");
    private readonly ClassificationReady ready = new();
    private readonly TagRequestServer server;
    private readonly IIpcClient client;

    public TagRequestsShould()
    {
        var socket = Path.Combine(folder.FullName, "run", "photos.sock");
        ready.Set();
        server = ServerOn(socket, ready);
        client = UnixSocketIpc.CreateClient(socket);
        var job = new SyncJobView(Guid.NewGuid(), Guid.NewGuid(), "Ada", "/photos", default);
        daemon.Jobs.Add((job, [new SyncScopeView("1") { Path = "Pictures" }, new SyncScopeView("2") { Path = "Pictures/Private", IsExcluded = true }]));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await server.StartAsync(Token);
        // The server starts in the background.
        for (var attempt = 0; !File.Exists(server.SocketPath) && attempt < 500; attempt++) await Task.Delay(10, Token);
        var connected = await client.ConnectAsync(Token);
        for (var attempt = 0; connected is Fail<Unit, IpcError> && attempt < 100; attempt++)
        {
            await Task.Delay(10, Token);
            connected = await client.ConnectAsync(Token);
        }

        _ = connected.ShouldBeOfType<Ok<Unit, IpcError>>();
    }

    [Fact]
    public async Task report_each_path_as_tagged_not_yet_known_or_outside()
    {
        _ = await fixture.AddFilesAsync("Pictures/beach.jpg", "Pictures/notes.pdf");

        (await TagAsync("/photos/Pictures/beach.jpg", "/photos/Pictures/../Pictures/notes.pdf", "/photos/Pictures/new.jpg", "/photos/Pictures/Private/a.jpg", "/photos/Music/a.jpg", "/elsewhere/a.jpg", "Pictures/beach.jpg")).ShouldBe([
            ("/photos/Pictures/beach.jpg", TaggingOutcome.Tagged),
            ("/photos/Pictures/../Pictures/notes.pdf", TaggingOutcome.Tagged),
            ("/photos/Pictures/new.jpg", TaggingOutcome.NotYetKnown),
            ("/photos/Pictures/Private/a.jpg", TaggingOutcome.Outside),
            ("/photos/Music/a.jpg", TaggingOutcome.Outside),
            ("/elsewhere/a.jpg", TaggingOutcome.Outside),
            ("Pictures/beach.jpg", TaggingOutcome.Outside)]);
        (await fixture.TagsAsync()).ShouldBe([("Pictures/beach.jpg", "jane doe", TagOrigin.User), ("Pictures/notes.pdf", "jane doe", TagOrigin.User)]);
    }

    [Fact]
    public async Task never_report_a_path_as_outside_while_cloudsync_is_stopped_or_cannot_list_its_folders()
    {
        _ = await fixture.AddFilesAsync("Pictures/beach.jpg");
        string[] paths = ["/photos/Pictures/beach.jpg", "/photos/Pictures/new.jpg", "/elsewhere/a.jpg"];
        (string, TaggingOutcome)[] expected = [(paths[0], TaggingOutcome.Tagged), (paths[1], TaggingOutcome.NotYetKnown), (paths[2], TaggingOutcome.NotYetKnown)];

        // In recovery mode the lists can be short, but the file listing is refused.
        daemon.Images.FailOnQuery = 1;
        (await TagAsync(paths)).ShouldBe(expected);
        daemon.ScopesFailure = "locked";
        (await TagAsync(paths)).ShouldBe(expected);
        daemon.JobsHang = true;
        (await TagAsync(paths)).ShouldBe(expected);
        daemon.Reachable = false;
        (await TagAsync(paths)).ShouldBe(expected);
    }

    [Fact]
    public async Task add_missing_categories_and_terms_as_active_external_ones_only_for_files_in_the_index()
    {
        _ = await fixture.AddFilesAsync("a.jpg");
        var generation = fixture.Store.Generation;

        await SendAsync(new TagFiles(Guid.NewGuid(), [
            new FileToTag("/photos/a.jpg", [new TagName(" Red  Kite ", " Birds "), new TagName("RED kite", "birds"), new TagName(" ", "Birds"), new TagName("x", " ")]),
            new FileToTag("/photos/new.jpg", [new TagName("cat", "Animals")])]));

        var category = Ok(await fixture.Store.CategoriesAsync(Token)).ShouldHaveSingleItem();
        category.Name.ShouldBe("Birds");
        var term = Ok(await fixture.Store.TermsAsync(Token)).ShouldHaveSingleItem();
        (term.Text, term.CategoryId, term.Source, term.Status).ShouldBe(("red kite", category.Id, TermSource.External, TermStatus.Active));
        (await fixture.TagsAsync()).ShouldBe([("a.jpg", "red kite", TagOrigin.User)]);
        fixture.Store.Generation.ShouldBeGreaterThan(generation);
    }

    [Fact]
    public async Task tag_with_an_existing_term_without_changing_it_and_leave_an_ignored_one_off()
    {
        _ = await fixture.AddFilesAsync("a.jpg");
        var people = await fixture.AddCategoryAsync("People");
        var jane = await fixture.AddTermAsync("jane doe", people.Id);
        var bob = await fixture.AddTermAsync("bob", people.Id, TermSource.Suggested, TermStatus.Ignored);
        var generation = fixture.Store.Generation;

        await SendAsync(new TagFiles(Guid.NewGuid(), [new FileToTag("/photos/a.jpg", [new TagName("Jane DOE", "PEOPLE"), new TagName("Bob", "people")])]));

        Ok(await fixture.Store.TermsAsync(Token)).ShouldBe([bob, jane]);
        (await fixture.TagsAsync()).ShouldBe([("a.jpg", "jane doe", TagOrigin.User)]);
        fixture.Store.Generation.ShouldBe(generation);
    }

    [Fact]
    public async Task keep_the_tags_through_a_reclassify_also_when_classification_had_added_the_same_one()
    {
        await fixture.SeedAsync(("red", "Colour"));
        _ = await fixture.AddFilesAsync("red.jpg");
        await fixture.Pending.RunAsync(Token);
        await SendAsync(new TagFiles(Guid.NewGuid(), [new FileToTag("/photos/red.jpg", [new TagName("red", "colour"), new TagName("kite", "Birds")])]));

        _ = await fixture.Reclassifier.RunAsync(Token);

        (await fixture.TagsAsync()).Where(tag => tag.Origin == TagOrigin.User).ShouldBe([("red.jpg", "kite", TagOrigin.User), ("red.jpg", "red", TagOrigin.User)]);
    }

    [Fact]
    public async Task untag_only_the_named_file_and_keep_the_term_however_often_it_is_asked()
    {
        _ = await fixture.AddFilesAsync("a.jpg", "b.jpg");
        _ = await TagAsync("/photos/a.jpg", "/photos/b.jpg");
        for (var time = 0; time < 2; time++)
        {
            var untag = new UntagFiles(Guid.NewGuid(), [new FileToTag("/photos/a.jpg", [new TagName("JANE doe", "people"), new TagName("nobody", "Nothing")])]);
            await SendAsync(untag);
            (await ResultAsync(untag.RequestId)).ShouldBe([("/photos/a.jpg", TaggingOutcome.Untagged)]);
        }

        (await fixture.TagsAsync()).ShouldBe([("b.jpg", "jane doe", TagOrigin.User)]);
        Ok(await fixture.Store.TermsAsync(Token)).ShouldHaveSingleItem();
        Ok(await fixture.Store.CategoriesAsync(Token)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task find_a_category_whatever_the_case_of_its_accented_letters()
    {
        _ = await fixture.AddFilesAsync("a.jpg");
        var events = await fixture.AddCategoryAsync("Événement");

        await SendAsync(new TagFiles(Guid.NewGuid(), [new FileToTag("/photos/a.jpg", [new TagName("noël", "événement"), new TagName("fête", "Été"), new TagName("plage", "été")])]));
        Ok(await fixture.Store.CategoriesAsync(Token)).Select(category => category.Name).ShouldBe([events.Name, "Été"], ignoreOrder: true);
        await SendAsync(new UntagFiles(Guid.NewGuid(), [new FileToTag("/photos/a.jpg", [new TagName("noël", "ÉVÉNEMENT")])]));

        (await fixture.TagsAsync()).Select(tag => tag.Term).ShouldBe(["fête", "plage"], ignoreOrder: true);
    }

    [Fact]
    public async Task find_a_file_below_a_sync_root_that_is_not_in_its_shortest_form()
    {
        _ = await fixture.AddFilesAsync("a.jpg");
        await fixture.ExecuteAsync("UPDATE Photos SET LocalPath = '/home/../photos//a.jpg'");

        (await TagAsync("/photos/a.jpg")).ShouldBe([("/photos/a.jpg", TaggingOutcome.Tagged)]);
    }

    [Fact]
    public async Task refuse_a_request_with_something_missing()
    {
        FileToTag[] wrong = [null!, new(null!, []), new("/photos/\0.jpg", []), new("/photos/a.jpg", null!), new("/photos/a.jpg", [null!]), new("/photos/a.jpg", [new TagName(null!, "People")]), new("/photos/a.jpg", [new TagName("x", null!)])];

        foreach (var file in wrong) await SendAsync(new TagFiles(Guid.NewGuid(), [file]), CommandOutcome.ValidationError);
    }

    [Fact]
    public async Task refuse_a_request_that_names_no_file()
    {
        await SendAsync(new TagFiles(Guid.NewGuid(), []), CommandOutcome.ValidationError);
        await SendAsync(new UntagFiles(Guid.NewGuid(), []), CommandOutcome.ValidationError);
    }

    [Fact]
    public async Task refuse_a_request_it_cannot_store_and_change_nothing()
    {
        _ = await fixture.AddFilesAsync("a.jpg");
        await fixture.RefuseTagsAsync();

        await SendAsync(new TagFiles(Guid.NewGuid(), [new FileToTag("/photos/a.jpg", [new TagName("cat", "Animals")])]), CommandOutcome.Rejected);

        Ok(await fixture.Store.CategoriesAsync(Token)).ShouldBeEmpty();
    }

    [Fact]
    public async Task keep_only_the_latest_result()
    {
        var first = new TagFiles(Guid.NewGuid(), [new FileToTag("/photos/a.jpg", [])]);
        await SendAsync(first);
        await SendAsync(first with { RequestId = Guid.NewGuid() });

        _ = (await client.QueryAsync(new GetTaggingResult(first.RequestId), Token)).ShouldBeOfType<Fail<TaggingResult, IpcError>>();
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void let_only_the_user_open_the_socket()
    {
        const UnixFileMode User = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

        File.GetUnixFileMode(server.SocketPath).ShouldBe(User);
        File.GetUnixFileMode(Path.GetDirectoryName(server.SocketPath)!).ShouldBe(User);
    }

    [Fact]
    public async Task remove_the_socket_when_the_app_closes()
    {
        await server.StopAsync(Token);

        File.Exists(server.SocketPath).ShouldBeFalse();
    }

    [Fact]
    public async Task not_listen_until_the_terms_are_copied_and_run_on_when_it_cannot_listen()
    {
        using var off = ServerOn(Path.Combine(folder.FullName, "off.sock"), new ClassificationReady());
        using var impossible = ServerOn(Path.Combine(folder.FullName, new string('x', 200)), ready);

        await off.StartAsync(Token);
        await impossible.StartAsync(Token);
        await impossible.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10), Token);

        File.Exists(off.SocketPath).ShouldBeFalse();
        await off.StopAsync(Token);
    }

    public async ValueTask DisposeAsync()
    {
        await client.DisposeAsync();
        await server.StopAsync(CancellationToken.None);
        server.Dispose();
        fixture.Dispose();
        folder.Delete(true);
    }

    private TagRequestServer ServerOn(string socket, ClassificationReady listenOnce)
        => new(new TagRequestHandler(fixture.Store, new SyncedFolders(() => daemon, TimeSpan.FromMilliseconds(500)), NullLogger<TagRequestHandler>.Instance), NullLogger<TagRequestServer>.Instance, socket, listenOnce);

    private async Task<List<(string Path, TaggingOutcome Outcome)>> TagAsync(params string[] paths)
    {
        var command = new TagFiles(Guid.NewGuid(), [.. paths.Select(path => new FileToTag(path, [new TagName("Jane Doe", "People")]))]);
        await SendAsync(command);

        return await ResultAsync(command.RequestId);
    }

    private async Task SendAsync(ICommand command, CommandOutcome expected = CommandOutcome.Accepted)
        => (await client.SendAsync(command, Token)).ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(expected);

    private async Task<List<(string Path, TaggingOutcome Outcome)>> ResultAsync(Guid requestId)
        => [.. (await client.QueryAsync(new GetTaggingResult(requestId), Token)).ShouldBeOfType<Ok<TaggingResult, IpcError>>().Value.Files.Select(file => (file.Path, file.Outcome))];
}
