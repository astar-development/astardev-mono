using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Classification;
using AStarDev.PhotoManager.Classification.Seeding;
using Microsoft.Extensions.Logging.Abstractions;
using static AStarDev.PhotoManager.TestsUnit.Classification.ClassificationFixture;

namespace AStarDev.PhotoManager.TestsUnit.Classification;

public sealed class ReclassifierShould : IDisposable
{
    private readonly ClassificationFixture fixture = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task tag_every_kind_of_file_and_record_the_run()
    {
        await FilesAsync("a/one.jpg", "a/two.jpg", "b/three.txt");

        (await fixture.Reclassifier.RunAsync(Token)).ShouldBe(ReclassifyOutcome.Completed);

        (await fixture.TagsAsync()).ShouldBe([("a/one.jpg", "jpg", TagOrigin.Automatic), ("a/two.jpg", "jpg", TagOrigin.Automatic), ("b/three.txt", "txt", TagOrigin.Automatic)]);
        Ok(await fixture.Store.LastReclassifyAsync(Token)).ShouldBeOfType<Option<ReclassifyRun>.Some>().Value.SeedVersion.ShouldBe("1");
        Ok(await fixture.Store.PendingFilesAsync(10, Token)).ShouldBeEmpty();
    }

    [Fact]
    public async Task report_progress_after_every_batch()
    {
        await FilesAsync("1.jpg", "2.jpg", "3.jpg", "4.jpg", "5.jpg");
        List<long> reports = [];
        AfterEachBatch(reports.Add);

        _ = await fixture.Reclassifier.RunAsync(Token);

        reports.ShouldBe([2, 4, 5]);
    }

    [Fact]
    public async Task give_the_same_tags_when_run_again_after_a_cancelled_run()
    {
        await FilesAsync("1.jpg", "2.jpg", "3.jpg", "4.jpg", "5.jpg");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        AfterEachBatch(_ => cancel.Cancel());

        _ = await Should.ThrowAsync<OperationCanceledException>(() => fixture.Reclassifier.RunAsync(cancel.Token));
        (fixture.Reclassifier.IsRunning, fixture.Reclassifier.LastOutcome).ShouldBe((false, null));
        Ok(await fixture.Store.LastReclassifyAsync(Token)).ShouldBeOfType<Option<ReclassifyRun>.None>();
        (await fixture.TagsAsync()).Count.ShouldBe(2);
        (await fixture.Reclassifier.RunIfNeededAsync(Token)).ShouldBe(ReclassifyOutcome.Completed);

        (await fixture.TagsAsync()).Count.ShouldBe(5);
    }

    [Fact]
    public async Task refuse_a_second_run_while_one_is_active()
    {
        await FilesAsync("1.jpg");
        Task<ReclassifyOutcome>? second = null;
        AfterEachBatch(_ => second = fixture.Reclassifier.RunAsync(Token));

        _ = await fixture.Reclassifier.RunAsync(Token);

        (await second.ShouldNotBeNull()).ShouldBe(ReclassifyOutcome.AlreadyRunning);
    }

    [Fact]
    public async Task leave_the_users_tags_alone()
    {
        var files = await FilesAsync("notes.txt");
        var jpg = Ok(await fixture.Store.TermsAsync(Token)).Single(term => term.Text == "jpg");
        _ = Ok(await fixture.Store.AddUserTagAsync(files[0].ItemId, jpg.Id, Token));

        _ = await fixture.Reclassifier.RunAsync(Token);

        (await fixture.TagsAsync()).ShouldBe([("notes.txt", "jpg", TagOrigin.User), ("notes.txt", "txt", TagOrigin.Automatic)]);
    }

    [Fact]
    public async Task start_over_when_a_term_is_added_during_the_run()
    {
        await FilesAsync("beach/1.jpg", "beach/2.jpg", "beach/3.jpg");
        var place = Ok(await fixture.Store.CategoriesAsync(Token)).Single(category => category.Name == "Place");
        List<long> reports = [];
        AfterEachBatch(done =>
        {
            reports.Add(done);
            if (reports.Count == 1) fixture.AddTermAsync("beach", place.Id).GetAwaiter().GetResult();
        });

        (await fixture.Reclassifier.RunAsync(Token)).ShouldBe(ReclassifyOutcome.Completed);

        reports.ShouldBe([2, 3, 2, 3]);
        (await fixture.TagsAsync()).Count(tag => tag.Term == "beach").ShouldBe(3);
    }

    [Fact]
    public async Task stop_after_three_passes_when_the_terms_keep_changing()
    {
        await FilesAsync("1.jpg");
        var place = Ok(await fixture.Store.CategoriesAsync(Token))[0];
        var passes = 0;
        AfterEachBatch(_ => fixture.AddTermAsync($"new{++passes}", place.Id).GetAwaiter().GetResult());

        _ = await fixture.Reclassifier.RunAsync(Token);

        passes.ShouldBe(3);
    }

    [Fact]
    public async Task run_only_when_none_finished_or_a_newer_seed_was_applied()
    {
        await FilesAsync("1.jpg");

        (await fixture.Reclassifier.RunIfNeededAsync(Token)).ShouldBe(ReclassifyOutcome.Completed);
        (await fixture.Reclassifier.RunIfNeededAsync(Token)).ShouldBe(ReclassifyOutcome.NotNeeded);
        fixture.Seed = SeedOf("2", ("png", "Colour"));
        _ = await fixture.Seeder.SeedAsync(Token);

        (await fixture.Reclassifier.RunIfNeededAsync(Token)).ShouldBe(ReclassifyOutcome.Completed);
    }

    [Fact]
    public async Task not_count_a_failed_run_as_finished()
    {
        await FilesAsync("1.jpg");
        await fixture.RefuseTagsAsync();

        (await fixture.Reclassifier.RunAsync(Token)).ShouldBe(ReclassifyOutcome.Failed);
        Ok(await fixture.Store.LastReclassifyAsync(Token)).ShouldBeOfType<Option<ReclassifyRun>.None>();
        await fixture.AllowTagsAsync();

        (await fixture.Reclassifier.RunIfNeededAsync(Token)).ShouldBe(ReclassifyOutcome.Completed);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task seed_and_reclassify_at_startup_only_when_switched_on(bool enabled, int tags)
    {
        _ = await fixture.AddFilesAsync("1.jpg");
        fixture.Seed = SeedOf("1", ("jpg", "Colour"));
        using var startup = new ClassificationStartup(new ClassificationSeeder(fixture.Store, () => fixture.Seed, NullLogger<ClassificationSeeder>.Instance), fixture.Reclassifier, enabled);

        await startup.StartAsync(Token);
        await startup.ExecuteTask.ShouldNotBeNull();

        (await fixture.TagsAsync()).Count.ShouldBe(tags);
        Ok(await fixture.Store.TermsAsync(Token)).Count.ShouldBe(tags);
    }

    public void Dispose() => fixture.Dispose();

    private async Task<List<ClassifiableFile>> FilesAsync(params string[] paths)
    {
        await fixture.SeedAsync(("jpg", "Colour"), ("txt", "Colour"));

        return await fixture.AddFilesAsync(paths);
    }

    private void AfterEachBatch(Action<long> act) => fixture.Reclassifier.Changed += () =>
    {
        if (fixture.Reclassifier is { IsRunning: true, FilesDone: > 0 and var done }) act(done);
    };
}
