using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.Memories;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Memories;

public sealed class MemoriesNotifierShould : IDisposable
{
    // 09:00 on 12 December 2026, UTC, which is also the local time zone here.
    private static readonly DateTimeOffset NineAm = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Today = NineAm.Date;
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly LocalisationService Spanish = LocalisationService.Load(typeof(LocalisationService).Assembly, "es-ES");
    private static readonly MemorySettings OnThisDayOnly = MemorySettings.Default with { FavouriteWeight = 0, ForgottenWeight = 0, ThinBelow = 1 };

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeTimeProvider time = new(NineAm);
    private readonly FakeDesktopNotifier desktop = new();

    public MemoriesNotifierShould() => time.SetLocalTimeZone(TimeZoneInfo.Utc);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task say_how_many_photos_were_taken_on_this_day_and_in_which_years()
    {
        foreach (var (name, yearsAgo) in new[] { ("a", 12), ("b", 12), ("c", 8), ("d", 5), ("e", 5) }) _ = await SeedAsync(name, Today.AddYears(-yearsAgo));
        await SaveAsync(OnThisDayOnly);

        var notified = await Notifier().NotifyAsync(Token);

        notified.ShouldBeOfType<Ok<MemoriesNotificationOutcome, string>>().Value.ShouldBe(MemoriesNotificationOutcome.NotClicked);
        var (notification, _) = desktop.Shown.ShouldHaveSingleItem();
        (notification.AppName, notification.Title, notification.Body, notification.ActionLabel).ShouldBe(("Photo and File Manager", "On this day", "5 photos from 2014, 2018 and 2021", "Show memories"));
    }

    [Theory]
    [InlineData(new[] { 1 }, "en-GB", "1 photo from 2025")]
    [InlineData(new[] { 1, 3 }, "en-GB", "2 photos from 2023 and 2025")]
    [InlineData(new[] { 1 }, "es-ES", "1 foto de 2025")]
    [InlineData(new[] { 1, 3, 9 }, "es-ES", "3 fotos de 2017, 2023 y 2025")]
    public void word_the_count_and_join_the_years_in_the_language_in_use(int[] yearsAgo, string language, string expected)
    {
        var groups = yearsAgo.Select(ago => new MemoryGroup(MemorySource.OnThisDay, Today.Year - ago, [new Photo()])).ToList();

        MemoriesNotifier.Body(groups, language == "es-ES" ? Spanish : English).ShouldBe(Option.Some(expected));
    }

    [Fact]
    public void title_the_notification_in_spanish_when_asked()
        => MemoriesNotifier.Title(Spanish).ShouldBe("Un día como hoy");

    [Fact]
    public async Task count_the_same_on_this_day_photos_the_memories_view_shows_today()
    {
        for (var number = 0; number < 40; number++) _ = await SeedAsync($"photo-{number}", Today.AddYears(-1 - (number % 6)).AddDays(number % 3 == 0 ? 0 : -60));

        _ = await Notifier().NotifyAsync(Token);

        var today = (await Picker().TodayAsync(MemoriesViewModel.DefaultCount, 0, Token)).ShouldBeOfType<Ok<IReadOnlyList<MemoryGroup>, string>>().Value;
        var onThisDay = today.Where(group => group.Source == MemorySource.OnThisDay).ToList();
        onThisDay.ShouldNotBeEmpty();
        desktop.Shown.ShouldHaveSingleItem().Notification.Body.ShouldBe(MemoriesNotifier.Body(onThisDay, English).ShouldBeOfType<Option<string>.Some>().Value);
    }

    [Fact]
    public async Task show_nothing_when_no_photo_was_taken_on_this_day_even_with_favourites_and_forgotten_photos_to_show()
    {
        var favourite = await SeedAsync("favourite", Today.AddDays(-40));
        _ = await new PhotoMarkStore(temporary.Database).SetFavouriteAsync(favourite.ItemId, true, Token);
        _ = await SeedAsync("forgotten", Today.AddYears(-3).AddDays(-60));

        var notified = await Notifier().NotifyAsync(Token);

        notified.ShouldBeOfType<Ok<MemoriesNotificationOutcome, string>>().Value.ShouldBe(MemoriesNotificationOutcome.NothingToShow);
        desktop.Shown.ShouldBeEmpty();
    }

    [Fact]
    public async Task show_nothing_once_switched_off()
    {
        _ = await SeedAsync("last-year", Today.AddYears(-1));
        (await Notifier().SaveSettingsAsync(new MemoriesNotificationSettings(false, new TimeOnly(9, 0)), Token)).ShouldBeOfType<Ok<MemoriesNotificationSettings, string>>();

        (await Notifier().NotifyAsync(Token)).ShouldBeOfType<Ok<MemoriesNotificationOutcome, string>>().Value.ShouldBe(MemoriesNotificationOutcome.Off);
        desktop.Shown.ShouldBeEmpty();
    }

    [Fact]
    public async Task wait_for_the_chosen_time()
    {
        _ = await SeedAsync("last-year", Today.AddYears(-1));
        _ = await Notifier().SaveSettingsAsync(new MemoriesNotificationSettings(true, new TimeOnly(9, 30)), Token);

        var early = await Notifier().NotifyAsync(Token);
        time.Advance(TimeSpan.FromMinutes(30));
        var onTime = await Notifier().NotifyAsync(Token);

        early.ShouldBeOfType<Ok<MemoriesNotificationOutcome, string>>().Value.ShouldBe(MemoriesNotificationOutcome.NotYet);
        onTime.ShouldBeOfType<Ok<MemoriesNotificationOutcome, string>>().Value.ShouldBe(MemoriesNotificationOutcome.NotClicked);
        desktop.Shown.Count.ShouldBe(1);
    }

    [Fact]
    public async Task notify_once_a_day_however_many_notifiers_ask()
    {
        _ = await SeedAsync("last-year", Today.AddYears(-1));

        _ = await Notifier().NotifyAsync(Token);
        var again = await Notifier().NotifyAsync(Token);
        time.Advance(TimeSpan.FromDays(1));
        var tomorrow = await Notifier().NotifyAsync(Token);

        again.ShouldBeOfType<Ok<MemoriesNotificationOutcome, string>>().Value.ShouldBe(MemoriesNotificationOutcome.AlreadyNotified);
        tomorrow.ShouldBeOfType<Ok<MemoriesNotificationOutcome, string>>().Value.ShouldBe(MemoriesNotificationOutcome.NotClicked);
        desktop.Shown.Count.ShouldBe(2);
    }

    [Fact]
    public async Task wait_up_to_twelve_hours_for_a_click_and_report_it()
    {
        _ = await SeedAsync("last-year", Today.AddYears(-1));
        desktop.Click = true;

        var notified = await Notifier().NotifyAsync(Token);

        notified.ShouldBeOfType<Ok<MemoriesNotificationOutcome, string>>().Value.ShouldBe(MemoriesNotificationOutcome.Clicked);
        desktop.Shown.ShouldHaveSingleItem().ClickTimeout.ShouldBe(TimeSpan.FromHours(12));
    }

    [Fact]
    public async Task say_why_the_notification_could_not_be_shown_and_not_try_again_today()
    {
        _ = await SeedAsync("last-year", Today.AddYears(-1));
        desktop.FailWith = "notify-send did not start.";

        var notified = await Notifier().NotifyAsync(Token);
        var again = await Notifier().NotifyAsync(Token);

        notified.ShouldBeOfType<Fail<MemoriesNotificationOutcome, string>>().Error.ShouldBe("notify-send did not start.");
        again.ShouldBeOfType<Ok<MemoriesNotificationOutcome, string>>().Value.ShouldBe(MemoriesNotificationOutcome.AlreadyNotified);
    }

    [Fact]
    public async Task start_on_at_nine_and_keep_the_settings_saved()
    {
        _ = await temporary.MigratedAsync();

        var defaults = (await Notifier().SettingsAsync(Token)).ShouldBeOfType<Ok<MemoriesNotificationSettings, string>>().Value;
        _ = await Notifier().SaveSettingsAsync(new MemoriesNotificationSettings(false, new TimeOnly(18, 45)), Token);

        defaults.ShouldBe(new MemoriesNotificationSettings(true, new TimeOnly(9, 0)));
        (await Notifier().SettingsAsync(Token)).ShouldBeOfType<Ok<MemoriesNotificationSettings, string>>().Value.ShouldBe(new MemoriesNotificationSettings(false, new TimeOnly(18, 45)));
    }

    public void Dispose() => temporary.Dispose();

    private MemoryPicker Picker() => new(temporary.Database, time, new Random(7));

    private MemoriesNotifier Notifier() => new(temporary.Database, Picker(), desktop, English, time, NullLogger<MemoriesNotifier>.Instance);

    private async Task SaveAsync(MemorySettings settings) => (await Picker().SaveSettingsAsync(settings, Token)).ShouldBeOfType<Ok<MemorySettings, string>>();

    private async Task<Photo> SeedAsync(string name, DateTime taken)
    {
        _ = await temporary.MigratedAsync();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = Guid.NewGuid(), AccountName = "ada", RelativePath = $"{name}.jpg", LocalPath = $"/home/ada/OneDrive/{name}.jpg", Size = 1_000,
            LocalHash = name, DateTaken = taken, DateTakenEstimated = false, Width = 1600, Height = 1200, MetadataState = ProcessingState.Done
        };
        await using var context = temporary.Database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }
}
