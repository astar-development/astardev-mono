using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Composition;
using AStarDev.CloudSync.UI.Duplicates;
using AStarDev.CloudSync.UI.Navigation;
using AStarDev.CloudSync.UI.Search;
using AStarDev.CloudSync.UI.TestsUnit.Connection;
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
        var lake = Guid.NewGuid();
        var asked = new List<GetDuplicateGroups>();
        var client = new FakeIpcClient([], available: true)
        {
            SearchCategoriesReply = new Ok<SearchCategoriesView, IpcError>(new SearchCategoriesView([
                new SearchCategoryView(Guid.NewGuid(), "Photo", [new SearchTermView(lake, "lake", 2), new SearchTermView(photo, "photo", 1)]),
                new SearchCategoryView(Guid.NewGuid(), "Music", [new SearchTermView(Guid.NewGuid(), "jazz", 1)])])),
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

        screen.Categories.Select(category => category.Header).ShouldBe(["Photo", "Music"]);
        screen.Categories[0].Terms.Select(term => term.Label).ShouldBe(["lake (2)", "photo (1)"]);
        screen.NameFilter = "  holiday ";
        screen.MinimumSize = "1.5";
        screen.MinimumSizeUnit = SearchSizeUnit.MiB;
        screen.Categories[0].Terms[1].IsSelected = true;
        await screen.FilterCommand.ExecuteAsync(null);

        var sent = asked[^1];
        (sent.Name, sent.MinimumSize, sent.Skip).ShouldBe(("holiday", 1572864L, 0));
        sent.TermIds.ShouldBe([photo]);
        screen.Categories[0].Header.ShouldBe("Photo (1 selected)");
        (screen.FilterLabel, screen.NameHint, screen.MinimumSizeLabel, screen.CategoriesLabel, screen.CategoriesNote).ShouldBe(("Filter", "File name contains", "Minimum size", "Categories", "Only categories with files linked to their terms are shown."));

        screen.MinimumSize = "lots";
        await screen.FilterCommand.ExecuteAsync(null);

        asked[^1].ShouldBe(sent);
        screen.ErrorMessage.ShouldBe("Enter the size as a number of zero or more.");
    }

    [Fact]
    public async Task KeepTheLastCopyUnselectable()
    {
        var client = new FakeIpcClient([], available: true) { DuplicateGroupsReply = _ => Groups(Group(2, Copy("a/photo.jpg"), Copy("b/photo.jpg")), Group(3, Copy("c/doc.txt"), Copy("d/doc.txt"))) };
        using var host = Create(client, new FakeThumbnailLoader());
        var screen = host.Screen<DuplicatesViewModel>();
        await screen.OpenAsync(Token);
        var pair = screen.Groups[0].Copies;
        var partlyRead = screen.Groups[1].Copies;

        pair[0].IsSelected = true;
        pair[1].IsSelected = true;
        partlyRead[0].IsSelected = true;
        partlyRead[1].IsSelected = true;

        (pair[0].IsSelected, pair[1].IsSelected).ShouldBe((true, false));
        (pair[0].CanSelect, pair[1].CanSelect).ShouldBe((true, false));
        (partlyRead[0].IsSelected, partlyRead[1].IsSelected).ShouldBe((true, true));

        pair[0].IsSelected = false;

        pair[1].CanSelect.ShouldBeTrue();
    }

    [Fact]
    public async Task SendNothingWhenConfirmationIsCancelled()
    {
        var client = new FakeIpcClient([], available: true) { DuplicateGroupsReply = _ => Groups(Group(2, Copy("a/photo.jpg"), Copy("b/photo.jpg"))) };
        using var host = Create(client, new FakeThumbnailLoader());
        var screen = host.Screen<DuplicatesViewModel>();
        await screen.OpenAsync(Token);
        screen.Groups[0].Copies[0].IsSelected = true;

        screen.RequestRemovalCommand.Execute(null);

        screen.IsConfirmingRemoval.ShouldBeTrue();
        screen.RemovalConfirmationText.ShouldBe("Move 1 file (1.5 KiB) to the trash? It will also be deleted from OneDrive.");

        screen.CancelRemovalCommand.Execute(null);
        await screen.ConfirmRemovalCommand.ExecuteAsync(null);

        screen.IsConfirmingRemoval.ShouldBeFalse();
        client.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task SendTheChosenCopiesAndShowWhatHappened()
    {
        var removed = Copy("a/photo.jpg");
        var client = new FakeIpcClient([], available: true)
        {
            DuplicateGroupsReply = _ => Groups(Group(2, removed, Copy("b/photo.jpg"))),
            DuplicateRemovalReply = _ => new Ok<DuplicateRemovalView, IpcError>(new DuplicateRemovalView([new DuplicateCopyRemovalView(removed.ItemId, removed.Path, DuplicateRemovalOutcome.TrashFailed, "no trash here")]))
        };
        using var host = Create(client, new FakeThumbnailLoader());
        var screen = host.Screen<DuplicatesViewModel>();
        await screen.OpenAsync(Token);
        screen.Groups[0].Copies[0].IsSelected = true;
        screen.RequestRemovalCommand.Execute(null);

        await screen.ConfirmRemovalCommand.ExecuteAsync(null);

        var command = client.Sent.ShouldHaveSingleItem().ShouldBeOfType<RemoveDuplicateCopies>();
        var group = command.Groups.ShouldHaveSingleItem();
        (group.Size, group.Hash, group.ItemIds.Single()).ShouldBe((1536L, "hash", removed.ItemId));
        screen.RemovalResults.ShouldBe(["photo.jpg: not removed, the trash refused it (no trash here)"]);
        screen.Groups[0].Copies.ShouldAllBe(copy => !copy.IsSelected);
    }

    [Fact]
    public async Task DisableDeleteOffLinux()
    {
        var client = new FakeIpcClient([], available: true)
        {
            DuplicateGroupsReply = _ => Groups(Group(2, Copy("a/photo.jpg"), Copy("b/photo.jpg"))),
            DuplicateRemovalSupportReply = new Ok<DuplicateRemovalSupportView, IpcError>(new DuplicateRemovalSupportView(DuplicateRemovalSupport.NotLinux))
        };
        using var host = Create(client, new FakeThumbnailLoader());
        var screen = host.Screen<DuplicatesViewModel>();
        await screen.OpenAsync(Token);
        screen.Groups[0].Copies[0].IsSelected = true;

        screen.RequestRemovalCommand.Execute(null);

        screen.Groups.ShouldHaveSingleItem();
        screen.CanRemove.ShouldBeFalse();
        screen.RemovalUnavailableText.ShouldBe("Removing copies is supported on Linux only.");
        screen.IsConfirmingRemoval.ShouldBeFalse();
        client.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task SizeTheTilesFromItsOwnSettingAndSaveANewSizeOnceTheSliderRests()
    {
        var client = new FakeIpcClient([], available: true)
        {
            SettingsReply = new Ok<SettingsView, IpcError>(new SettingsView(new Dictionary<string, string> { ["search.thumbnail-size"] = "128", ["duplicates.thumbnail-size"] = "96" })),
            DuplicateGroupsReply = _ => Groups(Group(2, Copy("a/photo.jpg"), Copy("b/photo.jpg")))
        };
        var timers = new ManualTimerProvider();
        using var host = Create(client, new FakeThumbnailLoader(), timers);
        var screen = host.Screen<DuplicatesViewModel>();

        await screen.OpenAsync(Token);

        screen.ThumbnailSize.Value.ShouldBe(96);
        screen.ThumbnailSizeLabel.ShouldBe("Thumbnail size");

        screen.ThumbnailSize.Value = 256;
        timers.FireDue();
        await screen.ThumbnailSize.Saved.WaitAsync(Token);

        client.Sent.ShouldHaveSingleItem().ShouldBe(new SetSetting("duplicates.thumbnail-size", "256"));
    }

    [Fact]
    public async Task SizeTheTilesAt64WhenTheStoredSizeIsInvalid()
    {
        var client = new FakeIpcClient([], available: true)
        {
            SettingsReply = new Ok<SettingsView, IpcError>(new SettingsView(new Dictionary<string, string> { ["duplicates.thumbnail-size"] = "1000" }))
        };
        using var host = Create(client, new FakeThumbnailLoader());
        var screen = host.Screen<DuplicatesViewModel>();

        await screen.OpenAsync(Token);

        screen.ThumbnailSize.Value.ShouldBe(64);
    }

    private static Ok<DuplicateGroupsView, IpcError> Groups(params DuplicateGroupView[] groups) => new(new DuplicateGroupsView(groups.Length, 0, 0, groups));

    private static DuplicateGroupView Group(int copyCount, params DuplicateCopyView[] copies) => new(Guid.NewGuid(), "me@example.com", 1536, "hash", copyCount, 1536L * (copyCount - 1), copies);

    private static DuplicateCopyView Copy(string path) => new(Guid.NewGuid(), path, "/root/" + path, ["Photo"], null);

    private static IHost Create(FakeIpcClient client, FakeThumbnailLoader loader, TimeProvider? time = null)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddCloudSyncUi();
        builder.Services.AddSingleton<Func<IIpcClient>>(_ => () => client);
        builder.Services.AddSingleton<IThumbnailLoader>(loader);
        if (time is not null) builder.Services.AddSingleton(time);

        return builder.Build();
    }

    private sealed class FakeThumbnailLoader : IThumbnailLoader
    {
        public Task<IImage?> LoadAsync(string path, CancellationToken cancellationToken) => Task.FromResult<IImage?>(new DrawingImage());
    }
}
