using System.Collections.Concurrent;
using System.Globalization;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Classification.Screen;
using AStarDev.PhotoAndFileManager.Localisation;
using static AStarDev.PhotoAndFileManager.TestsUnit.Classification.ClassificationFixture;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification.Screen;

public sealed class ClassificationReclassifyViewModelShould : IDisposable
{
    private readonly ClassificationFixture fixture = new();
    private readonly ConcurrentQueue<string> texts = [];
    private readonly ClassificationReclassifyViewModel screen;
    private int finished;

    public ClassificationReclassifyViewModelShould()
    {
        screen = new ClassificationReclassifyViewModel(fixture.Reclassifier, fixture.Store, LocalisationService.Load(typeof(LocalisationService).Assembly, "en-GB"), CultureInfo.InvariantCulture, action => action());
        screen.Finished += () => finished++;
        screen.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(screen.StatusText)) texts.Enqueue(screen.StatusText);
        };
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task say_that_no_run_ever_finished()
    {
        await screen.LoadStatusCommand.ExecuteAsync(null);

        (screen.StatusText, screen.IsRunning, screen.StartCommand.CanExecute(null)).ShouldBe(("Never finished yet", false, true));
    }

    [Fact]
    public async Task run_and_show_the_progress_then_when_it_finished()
    {
        await FilesAsync();

        await screen.StartCommand.ExecuteAsync(null);
        await StatusAsync();

        texts.ShouldContain("Classifying… files so far: 2");
        texts.ShouldContain("Classifying… files so far: 3");
        screen.StatusText.ShouldStartWith("Last finished ");
        (finished, screen.IsRunning, screen.StartCommand.CanExecute(null)).ShouldBe((1, false, true));
        (await fixture.TagsAsync()).Count.ShouldBe(3);
    }

    [Fact]
    public async Task show_a_run_started_elsewhere_and_refuse_another_meanwhile()
    {
        await FilesAsync();
        List<(bool Running, bool CanStart)> during = [];
        fixture.Reclassifier.Changed += () =>
        {
            if (fixture.Reclassifier.IsRunning) during.Add((screen.IsRunning, screen.StartCommand.CanExecute(null)));
        };

        _ = await fixture.Reclassifier.RunIfNeededAsync(Token);
        await StatusAsync();

        during.ShouldNotBeEmpty();
        during.ShouldAllBe(state => state.Running && !state.CanStart);
        (finished, screen.IsRunning).ShouldBe((1, false));
    }

    [Fact]
    public async Task say_that_a_run_stopped_early()
    {
        await FilesAsync();
        await fixture.RefuseTagsAsync();

        await screen.StartCommand.ExecuteAsync(null);
        await StatusAsync();

        screen.StatusText.ShouldBe("Classifying stopped early. The log says why.");
        finished.ShouldBe(1);
    }

    [Fact]
    public async Task notice_a_run_that_ended_before_the_ui_thread_saw_it_start()
    {
        await FilesAsync();
        Queue<Action> waiting = [];
        var slow = new ClassificationReclassifyViewModel(fixture.Reclassifier, fixture.Store, LocalisationService.Load(typeof(LocalisationService).Assembly, "en-GB"), CultureInfo.InvariantCulture, waiting.Enqueue);
        var ended = 0;
        slow.Finished += () => ended++;

        _ = await fixture.Reclassifier.RunAsync(Token);
        while (waiting.TryDequeue(out var action)) action();
        await slow.LoadStatusCommand.ExecutionTask!;

        ended.ShouldBe(1);
        slow.StatusText.ShouldStartWith("Last finished ");
    }

    [Fact]
    public async Task not_call_a_cancelled_run_a_failure()
    {
        await FilesAsync();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        fixture.Reclassifier.Changed += cancel.Cancel;

        _ = await Should.ThrowAsync<OperationCanceledException>(() => fixture.Reclassifier.RunAsync(cancel.Token));
        await StatusAsync();

        (screen.StatusText, screen.IsRunning).ShouldBe(("Never finished yet", false));
    }

    public void Dispose() => fixture.Dispose();

    private async Task FilesAsync()
    {
        await fixture.SeedAsync(("jpg", "Colour"));
        _ = await fixture.AddFilesAsync("1.jpg", "2.jpg", "3.jpg");
    }

    // The end of a run starts reading the status without waiting for it.
    private Task StatusAsync() => screen.LoadStatusCommand.ExecutionTask ?? Task.CompletedTask;
}
