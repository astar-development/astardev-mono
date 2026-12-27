using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.Memories;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Places;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Avalonia;
using Avalonia.Media;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Memories;

public sealed class MemoriesViewModelShould : IDisposable
{
    // Noon on 12 December 2026, UTC, which is also the local time zone here.
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Today = Now.DateTime;
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeTimeProvider time = new(Now);

    public MemoriesViewModelShould() => time.SetLocalTimeZone(TimeZoneInfo.Utc);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task group_on_this_day_by_year_newest_first_headed_by_how_long_ago_and_the_most_common_place()
    {
        _ = await SeedAsync("spain-1", Today.AddYears(-8), places: ["spain", "zaragoza"]);
        _ = await SeedAsync("spain-2", Today.AddYears(-8), places: ["spain"]);
        _ = await SeedAsync("france", Today.AddYears(-8), places: ["france"]);
        _ = await SeedAsync("paris", Today.AddYears(-1), latitude: 48.8584, longitude: 2.2945);
        var nowhere = await SeedAsync("nowhere", Today.AddYears(-2));
        await temporary.TagAsync(nowhere.ItemId, ("Scene", "beach"), ("Place", "bath"));
        await temporary.SetStatusAsync("bath", TermStatus.Ignored);
        await SaveAsync(MemorySettings.Default with { FavouriteWeight = 0, ForgottenWeight = 0, ThinBelow = 1 });

        var memories = await LoadedAsync();

        memories.Sections.Select(section => (section.Heading, section.Photos.Count)).ShouldBe([("A year ago, Paris, France", 1), ("2 years ago", 1), ("8 years ago, Spain", 3)]);
        memories.MessageText.ShouldBeEmpty();
    }

    [Fact]
    public async Task head_favourites_and_forgotten_photos_with_their_year()
    {
        var favourite = await SeedAsync("favourite", new DateTime(2026, 5, 1));
        _ = await new PhotoMarkStore(temporary.Database).SetFavouriteAsync(favourite.ItemId, true, Token);
        _ = await SeedAsync("forgotten", new DateTime(2015, 3, 1));
        await SaveAsync(MemorySettings.Default with { OnThisDayWeight = 0 });

        var memories = await LoadedAsync();

        memories.Sections.Select(section => section.Heading).ShouldBe(["Favourites from 2026", "Rediscovered from 2015"]);
        memories.Sections[0].Photos[0].IsFavourite.ShouldBeTrue();
    }

    [Fact]
    public async Task say_when_there_is_nothing_to_show_today()
    {
        _ = await SeedAsync("this-morning", Today.AddHours(-2));

        var memories = await LoadedAsync();

        memories.Sections.ShouldBeEmpty();
        memories.MessageText.ShouldBe("No memories to show today. They appear once the photo index holds photos from earlier years.");
    }

    [Fact]
    public async Task show_the_same_selection_all_day_and_another_on_refresh()
    {
        for (var number = 0; number < 30; number++) _ = await SeedAsync($"photo-{number}", Today.AddYears(-1 - (number % 5)).AddDays(-number));
        await SaveAsync(MemorySettings.Default with { OnThisDayWeight = 0, FavouriteWeight = 0 });

        var first = Ids(await LoadedAsync(count: 4));
        time.Advance(TimeSpan.FromHours(6));
        var memories = await LoadedAsync(count: 4);
        var again = Ids(memories);
        await memories.RefreshCommand.ExecuteAsync(null);

        again.ShouldBe(first);
        Ids(memories).Count.ShouldBe(4);
        Ids(memories).ShouldNotBe(first);
    }

    [Fact]
    public async Task star_and_hide_a_photo_from_the_viewer_stepping_across_the_groups()
    {
        var older = await SeedAsync("older", Today.AddYears(-3));
        var newer = await SeedAsync("newer", Today.AddYears(-1));
        await SaveAsync(MemorySettings.Default with { FavouriteWeight = 0, ForgottenWeight = 0, ThinBelow = 1 });
        var memories = await LoadedAsync();

        memories.Sections[0].Photos[0].ItemId.ShouldBe(newer.ItemId);
        memories.OpenCommand.Execute(memories.Sections[0].Photos[0]);
        await memories.NextCommand.ExecuteAsync(null);
        await memories.ToggleFavouriteCommand.ExecuteAsync(memories.ViewedPhoto);
        await memories.ToggleNeverShowCommand.ExecuteAsync(memories.ViewedPhoto);

        memories.ViewedPhoto?.ItemId.ShouldBe(older.ItemId);
        memories.NextCommand.CanExecute(null).ShouldBeFalse();
        (memories.ViewedPhoto?.IsFavourite, memories.ViewedPhoto?.IsNeverShown).ShouldBe((true, true));
        var store = new PhotoMarkStore(temporary.Database);
        (await store.FavouritesAsync(Token)).ShouldBeOfType<Ok<IReadOnlySet<Guid>, string>>().Value.ShouldBe([older.ItemId]);
        (await store.NeverShownAsync(Token)).ShouldBeOfType<Ok<IReadOnlySet<Guid>, string>>().Value.ShouldBe([older.ItemId]);
    }

    public void Dispose() => temporary.Dispose();

    private static List<Guid> Ids(MemoriesViewModel memories) => [.. memories.Sections.SelectMany(section => section.Photos).Select(tile => tile.ItemId)];

    private async Task SaveAsync(MemorySettings settings)
        => (await new MemoryPicker(temporary.Database, time, new Random(7)).SaveSettingsAsync(settings, Token)).ShouldBeOfType<Ok<MemorySettings, string>>();

    private async Task<MemoriesViewModel> LoadedAsync(int count = MemoriesViewModel.DefaultCount)
    {
        _ = await temporary.MigratedAsync();
        var thumbnails = new ThumbnailCache(Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "thumbs"), long.MaxValue, TimeProvider.System);
        var memories = new MemoriesViewModel(
            new MemoryPicker(temporary.Database, time, new Random(7)), new Gazetteer(), time, new PhotoMarkStore(temporary.Database), thumbnails, new NoFolders(), English,
            CultureInfo.GetCultureInfo("en-GB"), _ => new FakeImage(), action => action(), count);
        await memories.LoadCommand.ExecuteAsync(null);

        return memories;
    }

    private async Task<Photo> SeedAsync(string name, DateTime taken, IReadOnlyList<string>? places = null, double? latitude = null, double? longitude = null)
    {
        _ = await temporary.MigratedAsync();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = Guid.NewGuid(), AccountName = "ada", RelativePath = $"{name}.jpg", LocalPath = $"/home/ada/OneDrive/{name}.jpg", Size = 1_000,
            LocalHash = name, DateTaken = taken, DateTakenEstimated = false, Width = 1600, Height = 1200,
            Latitude = latitude, Longitude = longitude, MetadataState = ProcessingState.Done
        };
        await using var context = temporary.Database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);
        await temporary.TagAsync(photo.ItemId, [.. (places ?? []).Select(place => ("Place", place))]);

        return photo;
    }

    private sealed class NoFolders : IFolderOpener
    {
        public Result<Unit, string> Open(string folder) => Unit.Instance;
    }

    private sealed class FakeImage : IImage
    {
        public Size Size => new(1, 1);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect)
        {
        }
    }
}
