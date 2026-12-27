using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Classification.Copying;
using AStarDev.PhotoAndFileManager.Classification.Screen;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.TestsUnit.Daemon;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using static AStarDev.PhotoAndFileManager.TestsUnit.Classification.ClassificationFixture;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification.Copying;

public sealed class ClassificationCopyShould : IDisposable
{
    private const string Indexed = "INSERT INTO SyncState (Id, ChangeCursor, RunNumber) VALUES (1, 1, 1)";

    private readonly ClassificationFixture fixture = new();
    private readonly FakeDaemon daemon = new() { Classifications = new FakeClassifications() };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private FakeClassifications Held => daemon.Classifications!;

    [Fact]
    public async Task keep_the_identity_source_and_status_of_every_term_and_store_every_tag_as_the_users()
    {
        var files = await SeedAsync();
        for (var number = 0; number < 600; number++) _ = Held.AddTerm("Place", $"town {number}", "Seed");
        var copy = Copy();

        (await copy.RunAsync(Token)).ShouldBeTrue();

        var categories = Ok(await fixture.Store.CategoriesAsync(Token)).ToDictionary(category => category.Id, category => category.Name);
        Ok(await fixture.Store.TermsAsync(Token)).Select(term => (term.Id, term.Text, categories[term.CategoryId], term.Source.ToString(), term.Status == TermStatus.Ignored))
            .ShouldBe(Held.Terms.Select(term => (term.Id, term.Text, Held.Categories.Single(category => category.Id == term.CategoryId).Name, term.Source, term.Ignored)), ignoreOrder: true);
        (await fixture.TagsAsync()).ShouldBe([("a.jpg", "beach", TagOrigin.User), ("a.jpg", "red", TagOrigin.User), ("b.pdf", "beach", TagOrigin.User)]);
        (copy.Status.State, copy.Status.TermsSent, copy.Status.TermsStored, copy.Status.TagsSent, copy.Status.TagsStored).ShouldBe((CopyState.Complete, 603, 603, 3, 3));
        files.Count.ShouldBe(2);
    }

    [Fact]
    public async Task keep_the_users_own_terms_and_tags_when_it_starts_and_when_it_starts_over()
    {
        var files = await SeedAsync();
        var (mine, colour) = (await fixture.AddCategoryAsync("Mine"), await fixture.AddCategoryAsync("colour"));
        // "red" is in CloudSync too, under another id and in a category of another id.
        var (own, red) = (await fixture.AddTermAsync("holiday", mine.Id), await fixture.AddTermAsync("red", colour.Id));
        _ = Ok(await fixture.Store.AddUserTagAsync(files[0].ItemId, own.Id, Token));
        _ = Ok(await fixture.Store.AddUserTagAsync(files[1].ItemId, red.Id, Token));
        // The files' tags are sent, but one file is not there, so the copy starts over.
        var late = new UserFileTagView(Guid.NewGuid(), Held.Terms[0].Id);
        Held.Tags.Add(late);
        var copy = Copy();

        (await copy.RunAsync(Token)).ShouldBeFalse();

        copy.Status.State.ShouldBe(CopyState.Incomplete);
        await CheckAsync();
        var again = await fixture.AddTermAsync("winter", mine.Id);
        _ = Ok(await fixture.Store.AddUserTagAsync(files[1].ItemId, again.Id, Token));
        (await copy.RunAsync(Token)).ShouldBeFalse();
        await CheckAsync(("b.pdf", "winter", TagOrigin.User));

        _ = Held.Tags.Remove(late);
        (await copy.RunAsync(Token)).ShouldBeTrue();

        (copy.Status.State, copy.Status.TermsStored, copy.Status.TagsSent, copy.Status.TagsStored).ShouldBe((CopyState.Complete, 3, 3, 3));
        await CheckAsync(("b.pdf", "winter", TagOrigin.User));

        async Task CheckAsync(params (string, string, TagOrigin)[] added)
        {
            (await fixture.TagsAsync()).ShouldBe(
                [("a.jpg", "beach", TagOrigin.User), ("a.jpg", "holiday", TagOrigin.User), ("a.jpg", "red", TagOrigin.User), ("b.pdf", "beach", TagOrigin.User), ("b.pdf", "red", TagOrigin.User), .. added]);
            // The user's "red" goes on as the one term of that name, as CloudSync's, whose id album rules may name.
            var terms = Ok(await fixture.Store.TermsAsync(Token));
            var one = terms.Single(term => term.Text == "red");
            (one.Id, one.Source).ShouldBe((Held.Terms[0].Id, TermSource.Seed));
            terms.Single(term => term.Text == "holiday").ShouldBe(own);
            Ok(await fixture.Store.CategoriesAsync(Token)).Select(category => category.Name).ShouldBe(["colour", "Mine", "Place"]);
        }
    }

    [Fact]
    public async Task take_over_what_changed_in_cloudsync_when_it_starts_over()
    {
        _ = await SeedAsync();
        Held.Tags.Add(new UserFileTagView(Guid.NewGuid(), Held.Terms[0].Id));
        var copy = Copy();
        (await copy.RunAsync(Token)).ShouldBeFalse();
        Held.Tags.RemoveAt(3);
        Held.Terms[1] = Held.Terms[1] with { Text = "shore", Ignored = true };
        Held.Categories[0] = Held.Categories[0] with { Name = "Shade" };

        (await copy.RunAsync(Token)).ShouldBeTrue();

        var shore = Ok(await fixture.Store.TermsAsync(Token)).Single(term => term.Id == Held.Terms[1].Id);
        (shore.Text, shore.Status).ShouldBe(("shore", TermStatus.Ignored));
        Ok(await fixture.Store.CategoriesAsync(Token)).Select(category => category.Name).ShouldBe(["Place", "Shade"]);
    }

    [Fact]
    public async Task finish_with_the_terms_of_a_cloudsync_without_user_tags()
    {
        _ = await SeedAsync();
        Held.Tags.Clear();
        var copy = Copy();

        (await copy.RunAsync(Token)).ShouldBeTrue();

        (copy.Status.State, copy.Status.TermsStored, copy.Status.TagsSent, copy.Status.TagsStored).ShouldBe((CopyState.Complete, 3, 0L, 0L));
        (await fixture.TagsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task never_copy_again_once_it_has_finished()
    {
        _ = await SeedAsync();
        _ = await Copy().RunAsync(Token);
        Held.Asked.Clear();
        Held.Tags.Clear();

        var restarted = Copy();

        (await restarted.RunAsync(Token)).ShouldBeTrue();
        (restarted.Status.TagsStored, Held.Asked.Count).ShouldBe((3, 0));
        (await fixture.TagsAsync()).Count.ShouldBe(3);
    }

    [Fact]
    public async Task carry_on_after_the_last_stored_page_when_interrupted()
    {
        _ = await SeedAsync();
        Held.TagsPerPage = 1;
        Held.Refuse = query => query is ListUserFileTags { After: not null } ? (IpcError)new ConnectionLost("Stopped.") : (IpcError?)null;
        var interrupted = Copy();

        (await interrupted.RunAsync(Token)).ShouldBeFalse();

        (interrupted.Status.State, interrupted.Status.TagsStored, (await fixture.TagsAsync()).Count).ShouldBe((CopyState.WaitingForCloudSync, 1, 1));
        Held.Refuse = _ => null;
        Held.Asked.Clear();
        var restarted = Copy();

        (await restarted.RunAsync(Token)).ShouldBeTrue();

        Held.Asked[0].ShouldBeOfType<ListUserFileTags>().After.ShouldNotBeNull();
        (restarted.Status.State, restarted.Status.TagsSent, restarted.Status.TagsStored, (await fixture.TagsAsync()).Count).ShouldBe((CopyState.Complete, 3, 3, 3));
    }

    [Fact]
    public async Task wait_for_cloudsync_and_record_nothing_while_it_is_stopped()
    {
        _ = await SeedAsync();
        daemon.Reachable = false;
        var copy = Copy();

        (await copy.RunAsync(Token)).ShouldBeFalse();

        copy.Status.State.ShouldBe(CopyState.WaitingForCloudSync);
        Ok(await fixture.Store.TermsAsync(Token)).ShouldBeEmpty();
        daemon.Reachable = true;
        (await copy.RunAsync(Token)).ShouldBeTrue();
    }

    [Fact]
    public async Task wait_until_every_file_was_listed_once()
    {
        _ = await SeedAsync(indexed: false);
        var copy = Copy();

        (await copy.RunAsync(Token)).ShouldBeFalse();

        (copy.Status.State, Held.Asked.Count).ShouldBe((CopyState.WaitingForIndex, 0));
    }

    [Fact]
    public async Task report_a_tag_whose_file_is_missing_and_start_over_until_it_is_there()
    {
        var files = await SeedAsync();
        await fixture.ExecuteAsync("DELETE FROM Photos WHERE RelativePath = 'b.pdf'");
        var (copy, screen) = Shown();

        (await copy.RunAsync(Token)).ShouldBeFalse();

        (copy.Status.State, copy.Status.TagsSent, copy.Status.TagsStored, copy.Status.TagsWithoutFile).ShouldBe((CopyState.Incomplete, 3, 2, 1));
        screen.StatusText.ShouldBe("The copy from CloudSync is not complete. Terms sent: 3, stored: 3. Tags sent: 3, stored: 2. Tags whose file is not listed here yet: 1. The copy will start over in a few minutes.");
        await using (var context = fixture.Database.CreateContext())
        {
            _ = context.Photos.Add(new() { ItemId = files[1].ItemId, RelativePath = "b.pdf" });
            _ = await context.SaveChangesAsync(Token);
        }

        (await copy.RunAsync(Token)).ShouldBeTrue();

        (copy.Status.TagsSent, copy.Status.TagsStored, (await fixture.TagsAsync()).Count).ShouldBe((3, 3, 3));
    }

    [Fact]
    public async Task start_over_when_a_tag_was_added_behind_the_page_being_read()
    {
        var files = await SeedAsync();
        Held.TagsPerPage = 1;
        var late = Held.AddTerm("Place", "lake");
        // Sorts before every other tag, so no later page holds it.
        var first = Held.Tags.MinBy(tag => $"{tag.ItemId}{tag.TermId}", StringComparer.Ordinal)!;
        Held.Terms[^1] = late with { Id = Guid.Empty };
        Held.Refuse = query =>
        {
            if (query is ListUserFileTags { After: not null } && Held.Tags.Count == 3) Held.Tags.Add(new UserFileTagView(first.ItemId, Guid.Empty));

            return null;
        };
        var (copy, screen) = Shown();

        (await copy.RunAsync(Token)).ShouldBeFalse();

        copy.Status.State.ShouldBe(CopyState.Incomplete);
        screen.StatusText.ShouldContain("Terms or tags changed in CloudSync during the copy.");
        (await copy.RunAsync(Token)).ShouldBeTrue();
        (copy.Status.TagsStored, files.Count).ShouldBe((4, 2));
    }

    [Fact]
    public async Task say_why_cloudsync_refused_and_not_take_that_for_a_cloudsync_without_classifications()
    {
        _ = await SeedAsync();
        Held.Refuse = query => query is ListUserFileTags ? (IpcError)new HandlerFailed("Tags cannot be listed while the database is in recovery mode.") : (IpcError?)null;
        var (copy, screen) = Shown();

        (await copy.RunAsync(Token)).ShouldBeFalse();

        copy.Status.State.ShouldBe(CopyState.Failed);
        screen.StatusText.ShouldBe("The terms and tags could not be copied from CloudSync: Tags cannot be listed while the database is in recovery mode. The copy will be tried again.");
        Held.Refuse = _ => null;
        (await copy.RunAsync(Token)).ShouldBeTrue();
    }

    [Fact]
    public async Task start_from_the_shipped_seed_when_cloudsync_no_longer_holds_classifications()
    {
        _ = await SeedAsync();
        Held.Refuse = FakeClassifications.NotHandled;
        fixture.Seed = SeedOf("1", ("jpg", "Colour"));
        var (copy, screen) = Shown();
        var ready = new ClassificationReady();
        using var startup = Startup(copy, ready, TimeProvider.System);

        await startup.StartAsync(Token);
        await startup.ExecuteTask.ShouldNotBeNull();

        (copy.Status.State, ready.IsReady).ShouldBe((CopyState.NotNeeded, true));
        screen.StatusText.ShouldBe("CloudSync no longer holds classifications, so nothing was copied and the shipped terms are used.");
        (await fixture.TagsAsync()).ShouldBe([("a.jpg", "jpg", TagOrigin.Automatic)]);
        (await Copy().RunAsync(Token)).ShouldBeTrue();
        Held.Asked.Count.ShouldBe(1);
    }

    [Fact]
    public async Task keep_what_was_stored_and_finish_when_cloudsync_stops_holding_classifications_halfway()
    {
        _ = await SeedAsync();
        Held.TagsPerPage = 1;
        Held.Refuse = query => query is ListUserFileTags { After: not null } ? FakeClassifications.NotHandled(query) : null;
        var (copy, screen) = Shown();

        (await copy.RunAsync(Token)).ShouldBeTrue();

        (copy.Status.State, copy.Status.TagsStored, (await fixture.TagsAsync()).Count, Ok(await fixture.Store.TermsAsync(Token)).Count).ShouldBe((CopyState.NotNeeded, 1, 1, 3));
        screen.StatusText.ShouldBe("CloudSync stopped holding classifications before the copy finished. What it had sent is kept, and the rest was not copied. Terms sent: 3, stored: 3. Tags sent: 1, stored: 1.");
    }

    [Fact]
    public async Task recognise_a_real_cloudsync_without_classifications_and_store_its_own_tags_again()
    {
        var files = await SeedAsync();
        await fixture.ExecuteAsync("UPDATE Photos SET TaggedTown = 'Leeds', TaggedCountry = 'United Kingdom'");
        await using (var context = fixture.Database.CreateContext())
        {
            _ = context.PersonTags.Add(new() { ItemId = files[0].ItemId, Name = "Ada" });
            _ = context.PhotoTags.Add(new() { ItemId = files[0].ItemId, Category = "Scene", Term = "beach", Sent = true });
            _ = await context.SaveChangesAsync(Token);
        }

        var socket = Path.Combine(Path.GetTempPath(), $"copy-{Guid.NewGuid():N}.sock");
        await using var server = UnixSocketIpc.CreateServer(socket, _ => { }, NullLogger.Instance);
        server.MapQuery<GetDaemonStatus, DaemonStatusView>((_, _) => Task.FromResult<Result<DaemonStatusView, IpcError>>(new DaemonStatusView(DaemonState.Running, "test", DateTimeOffset.UnixEpoch)));
        _ = (await server.StartAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();
        var copy = new ClassificationCopy(() => UnixSocketIpc.CreateClient(socket), fixture.Database, NullLogger<ClassificationCopy>.Instance);

        (await copy.RunAsync(Token)).ShouldBeTrue(copy.Status.ToString());

        copy.Status.State.ShouldBe(CopyState.NotNeeded);
        await using var after = fixture.Database.CreateContext();
        (after.Photos.Count(photo => photo.TaggedTown != null || photo.TaggedCountry != null), after.PersonTags.Count(), after.PhotoTags.Count(tag => tag.Sent)).ShouldBe((0, 0, 0));
        after.Settings.Single(setting => setting.Key == "Classification:Copy").Value.ShouldContain("\"NotNeeded\"");
    }

    [Fact]
    public async Task start_over_when_a_file_left_the_index_with_its_tags_and_came_back_during_the_copy()
    {
        var files = await SeedAsync();
        // The totals are asked for last, once every tag was stored.
        Held.Refuse = query =>
        {
            if (query is GetClassificationTerms { Take: 1 }) fixture.ExecuteAsync("DELETE FROM FileTags WHERE FileKey = (SELECT FileKey FROM Photos WHERE RelativePath = 'b.pdf')").GetAwaiter().GetResult();

            return null;
        };
        var copy = Copy();

        (await copy.RunAsync(Token)).ShouldBeFalse();

        (copy.Status.State, copy.Status.TagsSent, copy.Status.TagsStored).ShouldBe((CopyState.Incomplete, 3, 2));
        Held.Refuse = _ => null;
        (await copy.RunAsync(Token)).ShouldBeTrue();
        ((await fixture.TagsAsync()).Count, files.Count).ShouldBe((3, 2));
    }

    [Fact]
    public async Task hold_back_the_seed_and_classification_until_it_has_finished_and_then_run_both()
    {
        _ = await SeedAsync();
        daemon.Reachable = false;
        fixture.Seed = SeedOf("1", ("jpg", "Colour"));
        var (copy, screen) = Shown();
        var (ready, time) = (new ClassificationReady(), new FakeTimeProvider());
        using var startup = Startup(copy, ready, time);

        await startup.StartAsync(Token);
        await UntilAsync(() => copy.Status.State == CopyState.WaitingForCloudSync);

        (ready.IsReady, Ok(await fixture.Store.TermsAsync(Token)).Count).ShouldBe((false, 0));
        daemon.Reachable = true;
        await UntilAsync(() =>
        {
            time.Advance(TimeSpan.FromSeconds(15));

            return ready.IsReady;
        });
        await startup.ExecuteTask.ShouldNotBeNull();

        (await fixture.TagsAsync()).ShouldBe([("a.jpg", "beach", TagOrigin.User), ("a.jpg", "jpg", TagOrigin.Automatic), ("a.jpg", "red", TagOrigin.User), ("b.pdf", "beach", TagOrigin.User)]);
        screen.StatusText.ShouldBe("Copied from CloudSync. Terms sent: 3, stored: 3. Tags sent: 3, stored: 3.");
    }

    public void Dispose() => fixture.Dispose();

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 500 && !condition(); attempt++) await Task.Delay(10, Token);

        condition().ShouldBeTrue();
    }

    private ClassificationCopy Copy() => new(() => daemon, fixture.Database, NullLogger<ClassificationCopy>.Instance);

    private (ClassificationCopy Copy, ClassificationCopyViewModel Screen) Shown()
    {
        var copy = Copy();
        var english = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

        return (copy, new ClassificationCopyViewModel(copy, new ClassificationReady(), english, CultureInfo.GetCultureInfo("en-GB"), action => action()));
    }

    // Its terms are looked for only once told so, so files stay pending until then.
    private ClassificationStartup Startup(ClassificationCopy copy, ClassificationReady ready, TimeProvider time)
        => new(copy, fixture.Seeder, ready, fixture.Reclassifier, new PendingFileClassifier(fixture.Store, fixture.Vocabulary, Classifier, NullLogger<PendingFileClassifier>.Instance, ready), time);

    // Two files, and three terms of which "red" is on one file and "beach" on both.
    private async Task<List<ClassifiableFile>> SeedAsync(bool indexed = true)
    {
        var files = await fixture.AddFilesAsync("a.jpg", "b.pdf");
        if (indexed) await fixture.ExecuteAsync(Indexed);
        var (red, beach) = (Held.AddTerm("Colour", "red", "Seed"), Held.AddTerm("Place", "beach", "Suggested"));
        _ = Held.AddTerm("Place", "sand", "Auto", ignored: true);
        Held.Tags.AddRange([new(files[0].ItemId, red.Id), new(files[0].ItemId, beach.Id), new(files[1].ItemId, beach.Id)]);

        return files;
    }
}
