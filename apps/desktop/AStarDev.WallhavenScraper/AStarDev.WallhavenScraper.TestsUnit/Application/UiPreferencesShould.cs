using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Application;
using AStarDev.WallhavenScraper.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.WallhavenScraper.TestsUnit.Application;

public sealed class UiPreferencesShould : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("wallhaven-preferences-").FullName;
    private readonly FakeTimeProvider time = new();

    private string PreferencesPath => Path.Combine(folder, "ui-preferences.json");

    [Fact]
    public async Task RestoreTheSavedTileSize()
    {
        var preferences = Create();

        preferences.TileWidth = 400;
        time.Advance(UiPreferences.SaveDelay);
        await preferences.Saving;

        Create().TileWidth.ShouldBe(400);
    }

    [Fact]
    public async Task SaveOnlyOnceTheSliderHasStoppedMoving()
    {
        var preferences = Create();

        preferences.TileWidth = 300;
        time.Advance(UiPreferences.SaveDelay / 2);
        preferences.TileWidth = 500;
        time.Advance(UiPreferences.SaveDelay / 2);
        File.Exists(PreferencesPath).ShouldBeFalse();

        time.Advance(UiPreferences.SaveDelay / 2);
        await preferences.Saving;
        Create().TileWidth.ShouldBe(500);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json {")]
    [InlineData("{\"tileWidth\": \"wide\"}")]
    public async Task UseTheDefaultWhenTheFileIsMissingOrCorrupt(string? contents)
    {
        if (contents is not null) await File.WriteAllTextAsync(PreferencesPath, contents, TestContext.Current.CancellationToken);

        Create().TileWidth.ShouldBe(UiPreferences.DefaultTileWidth);
    }

    [Fact]
    public async Task KeepASavedTileSizeWithinTheSliderRange()
    {
        await File.WriteAllTextAsync(PreferencesPath, "{\"tileWidth\": 5000}", TestContext.Current.CancellationToken);

        Create().TileWidth.ShouldBe(UiPreferences.MaxTileWidth);
    }

    [Fact]
    public async Task ReportAFailedSave()
    {
        var preferences = new UiPreferences(Path.Combine(folder, "ui-preferences.json", "not-a-folder", "x.json"), time, NullLogger<UiPreferences>.Instance);
        await File.WriteAllTextAsync(PreferencesPath, "{}", TestContext.Current.CancellationToken);

        (await preferences.SaveAsync(TestContext.Current.CancellationToken)).ShouldBeOfType<Fail<Unit, ScraperError>>();
    }

    public void Dispose() => Directory.Delete(folder, true);

    private UiPreferences Create() => new(PreferencesPath, time, NullLogger<UiPreferences>.Instance);
}
