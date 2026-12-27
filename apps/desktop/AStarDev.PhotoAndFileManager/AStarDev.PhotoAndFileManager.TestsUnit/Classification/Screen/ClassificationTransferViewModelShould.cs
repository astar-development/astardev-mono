using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Classification.Screen;
using AStarDev.PhotoAndFileManager.Localisation;
using static AStarDev.PhotoAndFileManager.TestsUnit.Classification.ClassificationFixture;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification.Screen;

public sealed class ClassificationTransferViewModelShould : IDisposable
{
    private readonly ClassificationFixture fixture = new();
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("classification-transfer");
    private readonly Picker picker = new();
    private readonly ClassificationTransferViewModel screen;
    private int changes;

    public ClassificationTransferViewModelShould()
    {
        screen = new ClassificationTransferViewModel(fixture.Transfer, picker, picker, LocalisationService.Load(typeof(LocalisationService).Assembly, "en-GB"));
        screen.Changed += () => changes++;
        picker.Path = Path.Combine(folder.FullName, "classifications.json");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task export_over_an_older_file_and_import_the_result_unchanged()
    {
        var place = await fixture.AddCategoryAsync("Place");
        _ = await fixture.AddTermAsync("beach", place.Id);
        await File.WriteAllTextAsync(picker.Path!, "older", Token);

        await screen.ExportCommand.ExecuteAsync(null);
        screen.MessageText.ShouldBe($"Saved to {picker.Path}");
        folder.GetFiles().ShouldHaveSingleItem();
        await screen.ImportCommand.ExecuteAsync(null);

        screen.MessageText.ShouldBe("Import finished. Categories added: 0. Terms added or updated: 0.");
        changes.ShouldBe(1);
    }

    [Fact]
    public async Task import_what_is_missing()
    {
        await File.WriteAllTextAsync(picker.Path!, """{"version":1,"categories":[{"name":"Place"}],"terms":[{"text":"beach","category":"Place","source":"User","status":"Active"}]}""", Token);

        await screen.ImportCommand.ExecuteAsync(null);

        screen.MessageText.ShouldBe("Import finished. Categories added: 1. Terms added or updated: 1.");
        Ok(await fixture.Store.TermsAsync(Token)).ShouldHaveSingleItem().Text.ShouldBe("beach");
    }

    [Fact]
    public async Task say_why_an_invalid_file_was_not_imported()
    {
        await File.WriteAllTextAsync(picker.Path!, """{"version":2,"categories":[{"name":"Place"}],"terms":[]}""", Token);

        await screen.ImportCommand.ExecuteAsync(null);

        screen.MessageText.ShouldBe("The file was not imported because its version is not supported.");
        Ok(await fixture.Store.CategoriesAsync(Token)).ShouldBeEmpty();
        changes.ShouldBe(0);
    }

    [Fact]
    public async Task have_the_terms_read_again_when_an_import_stops_halfway()
    {
        await File.WriteAllTextAsync(picker.Path!, """{"version":1,"categories":[{"name":"Animal"}],"terms":[{"text":"cat","category":"Animal","source":"User","status":"Active"}]}""", Token);
        await fixture.ExecuteAsync("CREATE TRIGGER RefuseTerms BEFORE INSERT ON Terms BEGIN SELECT RAISE(FAIL, 'refused'); END");

        await screen.ImportCommand.ExecuteAsync(null);

        screen.MessageText.ShouldStartWith("The photo index could not be read or changed: ");
        Ok(await fixture.Store.CategoriesAsync(Token)).ShouldHaveSingleItem();
        changes.ShouldBe(1);
    }

    [Fact]
    public async Task refuse_a_file_that_is_missing_or_too_large()
    {
        await screen.ImportCommand.ExecuteAsync(null);
        screen.MessageText.ShouldStartWith($"The file {picker.Path} could not be read: ");

        await using (var file = File.Create(picker.Path!)) file.SetLength(ClassificationTransferViewModel.LargestImport + 1);
        await screen.ImportCommand.ExecuteAsync(null);

        screen.MessageText.ShouldBe($"The file {picker.Path} is too large to import.");
    }

    [Fact]
    public async Task say_why_an_export_failed_and_leave_nothing_behind()
    {
        // A folder with that name cannot be replaced by a file.
        _ = folder.CreateSubdirectory("classifications.json");

        await screen.ExportCommand.ExecuteAsync(null);

        screen.MessageText.ShouldStartWith($"The file {picker.Path} could not be saved: ");
        folder.GetFiles().ShouldBeEmpty();
    }

    [Fact]
    public async Task do_nothing_when_the_dialog_is_closed()
    {
        picker.Path = null;

        await screen.ExportCommand.ExecuteAsync(null);
        await screen.ImportCommand.ExecuteAsync(null);

        (screen.MessageText, changes).ShouldBe((string.Empty, 0));
    }

    public void Dispose()
    {
        fixture.Dispose();
        folder.Delete(true);
    }

    private sealed class Picker : ISaveFilePicker, IOpenFilePicker
    {
        public string? Path { get; set; }

        public Task<string?> PickSaveFileAsync(string title, string suggestedName, CancellationToken cancellationToken) => Task.FromResult(Path);

        public Task<string?> PickOpenFileAsync(string title, CancellationToken cancellationToken) => Task.FromResult(Path);
    }
}
