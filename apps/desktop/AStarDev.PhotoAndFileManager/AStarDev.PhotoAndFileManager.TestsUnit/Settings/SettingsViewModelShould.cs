using System.Globalization;
using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.Settings;
using AStarDev.PhotoAndFileManager.Tags;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.Ai;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Settings;

public sealed class SettingsViewModelShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly CultureInfo British = CultureInfo.GetCultureInfo("en-GB");

    private readonly string folder = Directory.CreateTempSubdirectory("settings-").FullName;
    private readonly TemporaryPhotoDatabase temporary = new();

    [Fact]
    public void list_every_ai_model_with_its_size_licence_and_whether_it_is_downloaded()
    {
        var store = new ModelStore(folder, new FakeModelServer().Client(), NullLogger<ModelStore>.Instance);
        var downloaded = store.PathOf(AiModels.FaceDetector);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(downloaded)!);
        File.WriteAllBytes(downloaded, [1]);

        var settings = new SettingsViewModel(store, new TagSettings(temporary.Database), new ThemeSettings(temporary.Database), _ => { }, new AStarDev.PhotoAndFileManager.Events.HomeSettings(temporary.Database), English, British, action => action());

        settings.Models.Select(row => row.Name).ShouldBe(AiModels.All.Select(model => model.Name));
        var clip = settings.Models[0];
        (clip.Size, clip.Licence, clip.Status).ShouldBe(("89 MB", "MIT", "Not downloaded yet"));
        var faces = settings.Models.Single(row => row.Model == AiModels.FaceDetector);
        (faces.Licence, faces.Status).ShouldBe(("MIT", "Downloaded"));
        settings.Models.Single(row => row.Model == AiModels.FaceRecogniser).Licence.ShouldBe("Apache-2.0");
    }

    [Fact]
    public async Task follow_a_download_as_it_goes()
    {
        var server = new FakeModelServer();
        var model = server.Serve("tiny", new byte[3_000_000]);
        var row = new ModelRowViewModel(model, 0, English, British);
        var store = new ModelStore(folder, server.Client(), NullLogger<ModelStore>.Instance);
        var statuses = new List<string>();
        store.Progress += download =>
        {
            row.Show(download, British);
            statuses.Add(row.Status);
        };

        _ = await store.EnsureAsync(model, TestContext.Current.CancellationToken);

        statuses.ShouldContain("Downloading: 35%");
        statuses[^1].ShouldBe("Downloaded");
        row.Show(new ModelDownload(model, 10, "No connection."), British);
        row.Status.ShouldBe("Not downloaded: No connection.");
    }

    [Fact]
    public async Task show_the_saved_tag_threshold_and_save_each_change_within_bounds()
    {
        var tags = new TagSettings(temporary.Database);
        _ = await tags.SaveThresholdAsync(0.65f, TestContext.Current.CancellationToken);
        var settings = new SettingsViewModel(new ModelStore(folder, new FakeModelServer().Client(), NullLogger<ModelStore>.Instance), tags, new ThemeSettings(temporary.Database), _ => { },
            new AStarDev.PhotoAndFileManager.Events.HomeSettings(temporary.Database), English, British, action => action());
        settings.TagThreshold.ShouldBe(0.50m);

        await settings.LoadAsync(TestContext.Current.CancellationToken);
        settings.TagThreshold.ShouldBe(0.65m);

        settings.TagThreshold = 0.75m;
        await settings.Saving;
        (await tags.ThresholdAsync(TestContext.Current.CancellationToken)).ShouldBe(0.75f);

        settings.TagThreshold = 1.2m;
        await settings.Saving;
        (await tags.ThresholdAsync(TestContext.Current.CancellationToken)).ShouldBe(TagSettings.MaximumThreshold);
    }

    [Fact]
    public async Task offer_system_light_and_dark_starting_with_system()
    {
        _ = await temporary.MigratedAsync();
        var settings = Settings(new ThemeSettings(temporary.Database), []);

        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.Themes.Select(theme => (theme.Name, theme.Display)).ShouldBe([("System", "System"), ("Light", "Light"), ("Dark", "Dark")]);
        settings.SelectedTheme.Name.ShouldBe("System");
    }

    [Fact]
    public async Task load_the_saved_theme_without_applying_it_again()
    {
        _ = await temporary.MigratedAsync();
        var themes = new ThemeSettings(temporary.Database);
        _ = await themes.SaveAsync("Dark", TestContext.Current.CancellationToken);
        var applied = new List<string>();
        var settings = Settings(themes, applied);

        await settings.LoadAsync(TestContext.Current.CancellationToken);

        (settings.SelectedTheme.Name, themes.Theme()).ShouldBe(("Dark", "Dark"));
        applied.ShouldBeEmpty();
    }

    [Fact]
    public async Task apply_a_chosen_theme_at_once_and_save_it_for_the_next_run()
    {
        _ = await temporary.MigratedAsync();
        var themes = new ThemeSettings(temporary.Database);
        var applied = new List<string>();
        var settings = Settings(themes, applied);
        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.SelectedTheme = settings.Themes.Single(theme => theme.Name == "Light");
        await settings.Saving;

        applied.ShouldBe(["Light"]);
        (themes.Theme(), settings.MessageText).ShouldBe(("Light", string.Empty));
    }

    [Fact]
    public void start_with_the_system_theme_when_none_is_saved_or_the_index_cannot_be_read()
        => new ThemeSettings(new AStarDev.PhotoAndFileManager.PhotoIndex.PhotoDatabase(Path.Combine(folder, "missing", "index.db"))).Theme().ShouldBe("System");

    [Fact]
    public async Task propose_home_from_the_library_until_the_user_sets_one_and_clear_it_again()
    {
        var database = await temporary.MigratedAsync();
        await using (var context = database.CreateContext())
        {
            _ = context.Photos.Add(new AStarDev.PhotoAndFileManager.PhotoIndex.Photo
            {
                ItemId = Guid.NewGuid(), RelativePath = "a.jpg", DateTaken = new DateTime(2024, 7, 14), DateTakenEstimated = false, Latitude = 51.5, Longitude = -0.12
            });
            _ = await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var homes = new AStarDev.PhotoAndFileManager.Events.HomeSettings(database);
        var settings = Settings(new ThemeSettings(database), []);
        await settings.LoadAsync(TestContext.Current.CancellationToken);
        var proposed = (settings.ProposedHomeText, settings.HomeLatitude);

        (settings.HomeLatitude, settings.HomeLongitude) = (36.72m, -4.42m);
        await settings.SaveHomeCommand.ExecuteAsync(null);
        var saved = await homes.HomeAsync(TestContext.Current.CancellationToken);
        await settings.ClearHomeCommand.ExecuteAsync(null);

        proposed.ShouldBe(("Proposed from your photos: 51.5000, -0.1200", null));
        saved.ShouldBe(AStarDev.FunctionalParadigm.Option.Some(new AStarDev.PhotoAndFileManager.Events.GeoPoint(36.72, -4.42)));
        (await homes.HomeAsync(TestContext.Current.CancellationToken)).ShouldBe(AStarDev.FunctionalParadigm.Option.None<AStarDev.PhotoAndFileManager.Events.GeoPoint>());
    }

    public void Dispose()
    {
        temporary.Dispose();
        Directory.Delete(folder, true);
    }

    private SettingsViewModel Settings(ThemeSettings themes, List<string> applied)
        => new(new ModelStore(folder, new FakeModelServer().Client(), NullLogger<ModelStore>.Instance), new TagSettings(temporary.Database), themes, applied.Add, new AStarDev.PhotoAndFileManager.Events.HomeSettings(temporary.Database), English, British, action => action());
}
