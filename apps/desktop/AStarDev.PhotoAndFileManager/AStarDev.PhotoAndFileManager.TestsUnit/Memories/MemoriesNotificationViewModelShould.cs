using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Composition;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.Memories;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Schedule;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.Wallpaper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Memories;

public sealed class MemoriesNotificationViewModelShould : IDisposable
{
    private static readonly DateTimeOffset EightAm = new(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeTimeProvider time = new(EightAm);
    private readonly FakeDesktopNotifier desktop = new();
    private readonly FakeProcessRunner runner = new();

    public MemoriesNotificationViewModelShould() => time.SetLocalTimeZone(TimeZoneInfo.Utc);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task load_and_save_switching_off_and_the_time()
    {
        var notification = await LoadedAsync();
        var defaults = (notification.IsEnabled, notification.NotifyAt);

        notification.IsEnabled = false;
        notification.NotifyAt = new TimeSpan(7, 15, 0);
        await notification.Saving;

        defaults.ShouldBe((true, new TimeSpan(9, 0, 0)));
        (await Notifier().SettingsAsync(Token)).ShouldBeOfType<Ok<MemoriesNotificationSettings, string>>().Value.ShouldBe(new MemoriesNotificationSettings(false, new TimeOnly(7, 15)));
        notification.MessageText.ShouldBeEmpty();
    }

    [Fact]
    public async Task notify_once_the_chosen_time_comes_while_the_app_is_open()
    {
        _ = await SeedAsync();
        var notification = await LoadedAsync();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var running = notification.RunAsync(stop.Token);

        time.Advance(TimeSpan.FromMinutes(59));
        await Task.Delay(100, Token);
        var early = desktop.Shown.Count;
        for (var minute = 0; minute < 3; minute++)
        {
            time.Advance(TimeSpan.FromMinutes(1));
            for (var attempt = 0; attempt < 100 && desktop.Shown.Count == 0; attempt++) await Task.Delay(10, Token);
        }

        await stop.CancelAsync();
        await running;

        early.ShouldBe(0);
        desktop.Shown.Count.ShouldBe(1);
    }

    [Fact]
    public async Task bring_the_window_forward_on_the_memories_when_the_notification_is_clicked()
    {
        _ = await SeedAsync();
        time.Advance(TimeSpan.FromHours(1));
        desktop.Click = true;
        var builder = Host.CreateApplicationBuilder();
        _ = builder.Services.AddPhotoManager();
        builder.Services.Replace(ServiceDescriptor.Singleton(temporary.Database));
        builder.Services.Replace(ServiceDescriptor.Singleton<TimeProvider>(time));
        builder.Services.Replace(ServiceDescriptor.Singleton<IDesktopNotifier>(desktop));
        using var host = builder.Build();
        var main = host.Services.GetRequiredService<MainWindowViewModel>();
        var forward = 0;
        main.ShowRequested += (_, _) => forward++;
        main.SelectedDestination = main.Destinations.Single(destination => destination.Area == MainWindowArea.Review);

        await main.MemoriesNotification.CheckAsync(Token);

        desktop.Shown.ShouldHaveSingleItem();
        (main.SelectedDestination.Area, main.SelectedHomeTab, forward).ShouldBe((MainWindowArea.Home, MainWindowViewModel.HomeMemoriesTab, 1));
    }

    [Fact]
    public async Task leave_the_window_alone_when_the_notification_is_not_clicked()
    {
        _ = await SeedAsync();
        time.Advance(TimeSpan.FromHours(1));
        var notification = await LoadedAsync();
        var clicked = 0;
        notification.Clicked += (_, _) => clicked++;

        await notification.CheckAsync(Token);

        desktop.Shown.ShouldHaveSingleItem();
        clicked.ShouldBe(0);
    }

    public void Dispose() => temporary.Dispose();

    // A unit folder beside the temporary photo index and a fake systemctl, so no test installs a timer on this machine.
    private ScheduleInstaller Installer()
        => new(runner, Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "systemd-user"), ["/opt/astardev/AStarDev.PhotoAndFileManager"], null, NullLogger<ScheduleInstaller>.Instance);

    private MemoriesNotifier Notifier()
        => new(temporary.Database, new MemoryPicker(temporary.Database, time, new Random(7)), desktop, English, time, NullLogger<MemoriesNotifier>.Instance);

    private async Task<MemoriesNotificationViewModel> LoadedAsync()
    {
        _ = await temporary.MigratedAsync();
        var notification = new MemoriesNotificationViewModel(Notifier(), Installer(), time, English);
        await notification.LoadCommand.ExecuteAsync(null);

        return notification;
    }

    private async Task<Photo> SeedAsync()
    {
        _ = await temporary.MigratedAsync();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = Guid.NewGuid(), AccountName = "ada", RelativePath = "last-year.jpg", LocalPath = "/home/ada/OneDrive/last-year.jpg", Size = 1_000,
            LocalHash = "last-year", DateTaken = EightAm.Date.AddYears(-1), DateTakenEstimated = false, Width = 1600, Height = 1200, MetadataState = ProcessingState.Done
        };
        await using var context = temporary.Database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }
}
