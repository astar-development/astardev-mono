using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Composition;
using AStarDev.CloudSync.UI.Duplicates;
using AStarDev.CloudSync.UI.Duplicates.Views;
using AStarDev.CloudSync.UI.Search;
using AStarDev.CloudSync.UI.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.UI.Layout.TestsUnit.Duplicates;

public sealed class DuplicatesViewShould
{
    [Fact]
    public Task show_the_whole_counter_when_the_first_page_arrives()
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
            var screen = host.Services.Screen<DuplicatesViewModel>();
            var window = HeadlessUi.Show(new DuplicatesView { DataContext = screen }, 1600);

            await screen.OpenAsync(TestContext.Current.CancellationToken);

            var counter = HeadlessUi.Settled(window, screen.Summary);
            counter.Bounds.Width.ShouldBeGreaterThanOrEqualTo(counter.DesiredSize.Width);
            window.Close();
        });

    private static DuplicateCopyView Copy(string path) => new(Guid.NewGuid(), path, "/root/" + path, ["Photo"], null);
}
