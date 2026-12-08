using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Composition;
using AStarDev.CloudSync.UI.Search;
using AStarDev.CloudSync.UI.Search.Views;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.UI.Layout.TestsUnit.Search;

public sealed class SearchViewDuplicatesShould
{
    [Fact]
    public Task show_the_whole_group_counter_when_the_first_page_arrives()
        => HeadlessUi.Run(async () =>
        {
            var client = new FakeIpcClient([], available: true)
            {
                DuplicateGroupsReply = _ => new Ok<DuplicateGroupsView, IpcError>(new DuplicateGroupsView(2_048, 1_536_000_000, 0, [new DuplicateGroupView(Guid.NewGuid(), "me@example.com", 1536, "hash", 2, 1536, [Copy("a/photo.jpg"), Copy("b/photo.jpg")])]))
            };
            var builder = Host.CreateApplicationBuilder();
            builder.Services.AddCloudSyncUi();
            builder.Services.AddSingleton<Func<IIpcClient>>(_ => () => client);
            builder.Services.AddSingleton<IThumbnailLoader>(new HeadlessUi.NoThumbnails());
            using var host = builder.Build();
            var screen = host.Services.Screen<SearchViewModel>();
            var window = HeadlessUi.Show(new SearchView { DataContext = screen }, 1600);

            await screen.OpenAsync(TestContext.Current.CancellationToken);
            screen.DuplicatesOnly = true;
            await screen.SearchCommand.ExecutionTask.ShouldNotBeNull();

            var counter = HeadlessUi.Settled(window, screen.Summary);
            counter.Bounds.Width.ShouldBeGreaterThanOrEqualTo(counter.DesiredSize.Width);
            window.Close();
        });

    [Fact]
    public Task resize_the_copy_tiles_at_once_from_the_slider()
        => HeadlessUi.Run(async () =>
        {
            var client = new FakeIpcClient([], available: true)
            {
                DuplicateGroupsReply = _ => new Ok<DuplicateGroupsView, IpcError>(new DuplicateGroupsView(1, 1536, 0, [new DuplicateGroupView(Guid.NewGuid(), "me@example.com", 1536, "hash", 2, 1536, [Copy("a/photo.jpg"), Copy("b/photo.jpg")])]))
            };
            var builder = Host.CreateApplicationBuilder();
            builder.Services.AddCloudSyncUi();
            builder.Services.AddSingleton<Func<IIpcClient>>(_ => () => client);
            builder.Services.AddSingleton<IThumbnailLoader>(new HeadlessUi.NoThumbnails());
            using var host = builder.Build();
            var screen = host.Services.Screen<SearchViewModel>();
            var window = HeadlessUi.Show(new SearchView { DataContext = screen }, 1600);
            await screen.OpenAsync(TestContext.Current.CancellationToken);
            screen.DuplicatesOnly = true;
            await screen.SearchCommand.ExecutionTask.ShouldNotBeNull();
            Dispatcher.UIThread.RunJobs();

            var tiles = HeadlessUi.Tiles(window);
            tiles.Count.ShouldBe(2);
            tiles[1].TranslatePoint(default, window).ShouldNotBeNull().Y.ShouldBe(tiles[0].TranslatePoint(default, window).ShouldNotBeNull().Y);
            var slider = window.GetVisualDescendants().OfType<Slider>().ShouldHaveSingleItem();
            AutomationProperties.GetName(slider).ShouldBe("Thumbnail size");

            slider.Value = 256;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            HeadlessUi.Tiles(window).ShouldAllBe(tile => tile.Bounds.Width == 256 && tile.Bounds.Height == 256);
            window.Close();
        });

    private static DuplicateCopyView Copy(string path) => new(Guid.NewGuid(), path, "/root/" + path, ["Photo"], null);
}
