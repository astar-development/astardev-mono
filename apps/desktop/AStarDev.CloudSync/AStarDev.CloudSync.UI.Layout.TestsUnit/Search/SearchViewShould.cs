using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Composition;
using AStarDev.CloudSync.UI.Search;
using AStarDev.CloudSync.UI.Search.Views;
using AStarDev.CloudSync.UI.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.UI.Layout.TestsUnit.Search;

public sealed class SearchViewShould
{
    [Fact]
    public Task show_the_whole_counter_when_the_first_page_arrives()
        => HeadlessUi.Run(async () =>
        {
            using var host = Create();
            var screen = host.Services.Screen<SearchViewModel>();
            var window = HeadlessUi.Show(new SearchView { DataContext = screen }, 1600);

            await screen.OpenAsync(TestContext.Current.CancellationToken);

            var counter = HeadlessUi.Settled(window, screen.Summary);
            counter.Text.ShouldBe("1–100 of 104,512 files");
            counter.Bounds.Width.ShouldBeGreaterThanOrEqualTo(counter.DesiredSize.Width);
            window.Close();
        });

    [Fact]
    public Task wrap_the_counter_below_the_paging_buttons_in_a_narrow_window()
        => HeadlessUi.Run(async () =>
        {
            using var host = Create();
            var screen = host.Services.Screen<SearchViewModel>();
            var window = HeadlessUi.Show(new SearchView { DataContext = screen }, 280);

            await screen.OpenAsync(TestContext.Current.CancellationToken);

            var counter = HeadlessUi.Settled(window, screen.Summary);
            var next = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, screen.NextLabel));
            counter.Bounds.Width.ShouldBeGreaterThanOrEqualTo(counter.DesiredSize.Width);
            counter.Bounds.Top.ShouldBeGreaterThanOrEqualTo(next.Bounds.Bottom);
            window.Close();
        });

    private static IHost Create()
    {
        var client = new FakeIpcClient([], available: true)
        {
            SearchReply = _ => new Ok<FileSearchView, IpcError>(new FileSearchView(104_512, [.. Enumerable.Range(0, 100).Select(index => new FileSearchResultView(Guid.NewGuid(), $"/photos/{index}.jpg", 1024, [], "Personal", null, null))]))
        };
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddCloudSyncUi();
        builder.Services.AddSingleton<Func<IIpcClient>>(_ => () => client);
        builder.Services.AddSingleton<IThumbnailLoader>(new HeadlessUi.NoThumbnails());

        return builder.Build();
    }
}
