using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Dashboard;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.Navigation;
using AStarDev.FunctionalParadigm;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AStarDev.CloudSync.UI.Layout.TestsUnit.Dashboard;

public sealed class DashboardViewShould
{
    [Fact]
    public Task fill_the_progress_column_with_a_full_progress_bar_after_the_window_widens()
        => HeadlessUi.Run(async () =>
        {
            var culture = new CultureService("en-GB");
            var strings = LocalisationCatalogue.Load(typeof(LocalisationCatalogue).Assembly, "en-GB").ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>().Value;
            var localisation = new LocalisationService(culture, new Dictionary<string, IReadOnlyDictionary<string, string>> { ["en-GB"] = strings }, "en-GB");
            var connection = new ConnectionViewModel(() => new FakeIpcClient([], available: false), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)) { State = ConnectionState.Connected };
            using var dashboard = new DashboardViewModel(localisation, culture, () => new NavigationService([]), new FixedSource(Running()), connection, TimeProvider.System);
            var window = HeadlessUi.Show(new UI.Dashboard.Views.DashboardView { DataContext = dashboard }, 700);
            await dashboard.RefreshAsync(TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            window.Width = 1600;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var bar = window.GetVisualDescendants().OfType<ProgressBar>().Single(control => control.IsEffectivelyVisible);
            var column = bar.GetVisualAncestors().OfType<StackPanel>().First(panel => panel.Margin.Left > 0);
            var indicator = bar.GetVisualDescendants().OfType<Control>().Single(control => control.Name == "PART_Indicator");
            bar.Bounds.Width.ShouldBe(column.Bounds.Width, 1);
            indicator.Bounds.Width.ShouldBe(bar.Bounds.Width, 1);
            window.Close();
        });

    private static DashboardSnapshot Running() => new(
        SyncHealth.Active,
        new(Option.None<DateTimeOffset>(), Option.None<DateTimeOffset>(), Option.None<DateTimeOffset>()),
        new(702144, Option.Some(702144L), Option.Some(ReconciliationStage.ExecuteQueue), Option.Some(4d), Option.Some(TimeSpan.FromMinutes(1))),
        [("OneDrive", ProviderHealth.Healthy)],
        new(1, 0, 0, 0),
        new(0, 0, 0),
        [],
        [],
        DashboardSetup.Ready);

    private sealed class FixedSource(DashboardSnapshot snapshot) : IDashboardSource
    {
        public Task<Result<DashboardSnapshot, IpcError>> GetSnapshotAsync(CancellationToken cancellationToken)
            => Task.FromResult<Result<DashboardSnapshot, IpcError>>(new Ok<DashboardSnapshot, IpcError>(snapshot));
    }
}
