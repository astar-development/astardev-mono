using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using AStarDev.WallhavenScraper.TagFlags;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AStarDev.WallhavenScraper.TestsUnit.TagFlags;

public sealed class TagFlagEditorViewModelShould
{
    private static readonly TagFlag beach = new(new WallhavenTagId(1), "beach", "Nature", false, false, false);
    private static readonly TagFlag janeDoe = new(new WallhavenTagId(2), "Jane Doe", "Models", false, true, true);

    private readonly IScrapeStore store = Substitute.For<IScrapeStore>();

    [Fact]
    public async Task SaveChangedFlags()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        store.LoadAllTagFlagsAsync(Arg.Any<CancellationToken>()).Returns(new Ok<IReadOnlyList<TagFlag>, ScraperError>([beach, janeDoe]));
        store.SaveTagFlagsAsync(Arg.Any<IReadOnlyList<TagFlag>>(), Arg.Any<CancellationToken>()).Returns(new Ok<Unit, ScraperError>(Unit.Instance));
        var editor = new TagFlagEditorViewModel(store, LocalisationService.Load(typeof(TagFlagEditorViewModel).Assembly, "en-GB"), NullLogger<TagFlagEditorViewModel>.Instance);
        await editor.LoadAsync(cancellationToken);

        editor.Tags.Single(tag => tag.Name == "beach").Ignore = true;
        await editor.SaveAsync(cancellationToken);
        await editor.SaveAsync(cancellationToken);

        // Only the edited tag is written, and once: after a save it is no longer a change.
        var ignoredBeach = beach with { Ignore = true };
        await store.Received(1).SaveTagFlagsAsync(Arg.Is<IReadOnlyList<TagFlag>>(saved => saved.SequenceEqual(new[] { ignoredBeach })), Arg.Any<CancellationToken>());
        await store.DidNotReceive().SaveTagFlagsAsync(Arg.Is<IReadOnlyList<TagFlag>>(saved => saved.Count != 1), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FilterTagsByName()
    {
        store.LoadAllTagFlagsAsync(Arg.Any<CancellationToken>()).Returns(new Ok<IReadOnlyList<TagFlag>, ScraperError>([beach, janeDoe]));
        var editor = new TagFlagEditorViewModel(store, LocalisationService.Load(typeof(TagFlagEditorViewModel).Assembly, "en-GB"), NullLogger<TagFlagEditorViewModel>.Instance);
        await editor.LoadAsync(TestContext.Current.CancellationToken);

        editor.Filter = "JANE";

        editor.Tags.ShouldHaveSingleItem().Name.ShouldBe("Jane Doe");
    }
}
