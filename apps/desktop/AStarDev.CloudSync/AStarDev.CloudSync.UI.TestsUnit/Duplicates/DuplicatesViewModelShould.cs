using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Composition;
using AStarDev.CloudSync.UI.Duplicates;
using AStarDev.CloudSync.UI.Navigation;
using AStarDev.CloudSync.UI.Search;
using AStarDev.CloudSync.UI.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.UI.TestsUnit.Duplicates;

public sealed class DuplicatesViewModelShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ShowGroupsFromTheDaemon()
    {
        var account = Guid.NewGuid();
        var askedGroups = new List<GetDuplicateGroups>();
        var askedCopies = new List<GetDuplicateCopies>();
        var client = new FakeIpcClient([], available: true)
        {
            DuplicateGroupsReply = query =>
            {
                askedGroups.Add(query);

                return new Ok<DuplicateGroupsView, IpcError>(new DuplicateGroupsView(1, 3072, 4, [new DuplicateGroupView(account, "me@example.com", 1536, "hash", 3, 3072, [Copy("a/photo.jpg"), Copy("b/photo.jpg")])]));
            },
            DuplicateCopiesReply = query =>
            {
                askedCopies.Add(query);

                return new Ok<DuplicateCopiesView, IpcError>(new DuplicateCopiesView(3, [Copy("c/photo.jpg")]));
            }
        };
        var loader = new FakeThumbnailLoader();
        using var host = Create(client, loader);
        var screen = host.Screen<DuplicatesViewModel>();

        await screen.OpenAsync(Token);
        await screen.ThumbnailsLoaded.WaitAsync(Token);

        (screen.Id, screen.Title).ShouldBe((ScreenId.Duplicates, "Duplicates"));
        ScreenIds.Primary.ShouldContain(ScreenId.Duplicates);
        askedGroups.ShouldHaveSingleItem().Skip.ShouldBe(0);
        var group = screen.Groups.ShouldHaveSingleItem();
        group.Heading.ShouldBe("3 copies of 1.5 KiB, 3.0 KiB wasted");
        group.AccountName.ShouldBe("me@example.com");
        group.Copies.Select(copy => (copy.Name, copy.Path, copy.HasThumbnail)).ShouldBe([("photo.jpg", "a/photo.jpg", true), ("photo.jpg", "b/photo.jpg", true)]);
        group.CanShowMoreCopies.ShouldBeTrue();
        screen.Summary.ShouldBe("1–1 of 1 group, 3.0 KiB wasted");
        screen.UnhashedText.ShouldBe("4 files on disk have no hash yet, so they are not checked.");
        screen.IsEmpty.ShouldBeFalse();

        await group.ShowMoreCopiesCommand.ExecuteAsync(null);

        (askedCopies.ShouldHaveSingleItem().AccountId, askedCopies[0].Size, askedCopies[0].Hash, askedCopies[0].Skip).ShouldBe((account, 1536L, "hash", 2));
        group.Copies.Select(copy => copy.Path).ShouldBe(["a/photo.jpg", "b/photo.jpg", "c/photo.jpg"]);
        group.CanShowMoreCopies.ShouldBeFalse();
    }

    [Fact]
    public async Task SendFiltersToTheDaemon()
    {
        var photo = Guid.NewGuid();
        var asked = new List<GetDuplicateGroups>();
        var client = new FakeIpcClient([], available: true)
        {
            SearchCategoriesReply = new Ok<SearchCategoriesView, IpcError>(new SearchCategoriesView([new ClassificationCategoryView(photo, "Photo"), new ClassificationCategoryView(Guid.NewGuid(), "Music")])),
            DuplicateGroupsReply = query =>
            {
                asked.Add(query);

                return new Ok<DuplicateGroupsView, IpcError>(new DuplicateGroupsView(40, 0, 0, []));
            }
        };
        using var host = Create(client, new FakeThumbnailLoader());
        var screen = host.Screen<DuplicatesViewModel>();
        await screen.OpenAsync(Token);
        await screen.NextPageCommand.ExecuteAsync(null);

        screen.Categories.Select(category => category.Name).ShouldBe(["Photo", "Music"]);
        screen.NameFilter = "  holiday ";
        screen.MinimumSize = "1.5";
        screen.MinimumSizeUnit = SearchSizeUnit.MiB;
        screen.Categories[0].IsSelected = true;
        await screen.FilterCommand.ExecuteAsync(null);

        var sent = asked[^1];
        (sent.Name, sent.MinimumSize, sent.Skip).ShouldBe(("holiday", 1572864L, 0));
        sent.CategoryIds.ShouldBe([photo]);
        (screen.FilterLabel, screen.NameHint, screen.MinimumSizeLabel, screen.CategoriesLabel).ShouldBe(("Filter", "File name contains", "Minimum size", "Categories"));

        screen.MinimumSize = "lots";
        await screen.FilterCommand.ExecuteAsync(null);

        asked[^1].ShouldBe(sent);
        screen.ErrorMessage.ShouldBe("Enter the size as a number of zero or more.");
    }

    private static DuplicateCopyView Copy(string path) => new(Guid.NewGuid(), path, "/root/" + path, ["Photo"], null);

    private static IHost Create(FakeIpcClient client, FakeThumbnailLoader loader)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddCloudSyncUi();
        builder.Services.AddSingleton<Func<IIpcClient>>(_ => () => client);
        builder.Services.AddSingleton<IThumbnailLoader>(loader);

        return builder.Build();
    }

    private sealed class FakeThumbnailLoader : IThumbnailLoader
    {
        public Task<IImage?> LoadAsync(string path, CancellationToken cancellationToken) => Task.FromResult<IImage?>(new DrawingImage());
    }
}
