using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Search;
using AStarDev.CloudSync.UI.Composition;
using AStarDev.CloudSync.UI.Search.Views;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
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
            await screen.SearchCommand.ExecuteAsync(null);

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
            await screen.SearchCommand.ExecuteAsync(null);

            var counter = HeadlessUi.Settled(window, screen.Summary);
            var next = window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, screen.NextLabel));
            counter.Bounds.Width.ShouldBeGreaterThanOrEqualTo(counter.DesiredSize.Width);
            counter.Bounds.Top.ShouldBeGreaterThanOrEqualTo(next.Bounds.Bottom);
            window.Close();
        });

    [Fact]
    public Task open_a_category_dropdown_and_tick_a_term_from_the_keyboard()
        => HeadlessUi.Run(async () =>
        {
            using var host = Create();
            var screen = host.Services.Screen<SearchViewModel>();
            var window = HeadlessUi.Show(new SearchView { DataContext = screen }, 1600);
            await screen.OpenAsync(TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            var dropdown = window.GetVisualDescendants().OfType<DropDownButton>().ShouldHaveSingleItem();
            AutomationProperties.GetName(dropdown).ShouldBe("Weather");

            dropdown.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            dropdown.Flyout.ShouldNotBeNull().IsOpen.ShouldBeTrue();
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            screen.Categories.ShouldHaveSingleItem().Terms.ShouldHaveSingleItem().IsSelected.ShouldBeTrue();
            window.Close();
        });

    [Fact]
    public Task wrap_the_tiles_to_the_window_and_resize_them_at_once_from_the_keyboard()
        => HeadlessUi.Run(async () =>
        {
            using var host = Create();
            var screen = host.Services.Screen<SearchViewModel>();
            var window = HeadlessUi.Show(new SearchView { DataContext = screen }, 1600);
            await screen.OpenAsync(TestContext.Current.CancellationToken);
            await screen.SearchCommand.ExecuteAsync(null);

            var first = HeadlessUi.Settled(window, "0.jpg").TranslatePoint(default, window).ShouldNotBeNull();
            var second = HeadlessUi.Settled(window, "1.jpg").TranslatePoint(default, window).ShouldNotBeNull();
            var last = HeadlessUi.Settled(window, "99.jpg").TranslatePoint(default, window).ShouldNotBeNull();
            second.Y.ShouldBe(first.Y);
            second.X.ShouldBeGreaterThan(first.X);
            last.Y.ShouldBeGreaterThan(first.Y);
            HeadlessUi.Tiles(window).ShouldAllBe(tile => tile.Bounds.Width == 64 && tile.Bounds.Height == 64);
            window.GetVisualDescendants().OfType<TextBlock>().Count(block => block.Text == "File").ShouldBe(100);

            var slider = window.GetVisualDescendants().OfType<Slider>().ShouldHaveSingleItem();
            AutomationProperties.GetName(slider).ShouldBe("Thumbnail size");
            slider.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            screen.ThumbnailSize.Value.ShouldBe(80);
            HeadlessUi.Tiles(window).ShouldAllBe(tile => tile.Bounds.Width == 80 && tile.Bounds.Height == 80);

            screen.ShowThumbnails = false;
            Dispatcher.UIThread.RunJobs();
            slider.IsEffectivelyVisible.ShouldBeFalse();
            HeadlessUi.Tiles(window).ShouldAllBe(tile => !tile.IsVisible);
            window.Close();
        });

    private static IHost Create()
    {
        var client = new FakeIpcClient([], available: true)
        {
            SearchCategoriesReply = new Ok<SearchCategoriesView, IpcError>(new SearchCategoriesView([new SearchCategoryView(Guid.NewGuid(), "Weather", [new SearchTermView(Guid.NewGuid(), "storm", 42)])])),
            SearchReply = _ => new Ok<FileSearchView, IpcError>(new FileSearchView(104_512, [.. Enumerable.Range(0, 100).Select(index => new FileSearchResultView(Guid.NewGuid(), $"/photos/{index}.jpg", 1024, [], "Personal", null, null))]))
        };
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddCloudSyncUi();
        builder.Services.AddSingleton<Func<IIpcClient>>(_ => () => client);
        return builder.Build();
    }
}
