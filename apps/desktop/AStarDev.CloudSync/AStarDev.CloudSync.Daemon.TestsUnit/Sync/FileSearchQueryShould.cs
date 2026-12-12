using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Sync;

public sealed class FileSearchQueryShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task give_the_local_path_only_for_a_file_on_disk()
    {
        var store = new StubStore(new Ok<FileSearchPage, StoreError>(new FileSearchPage(2, [Found("a/here.jpg", true), Found("a/online.jpg", false)])));

        var view = (await new FileSearchQuery(store).HandleAsync(new SearchFiles("", null, null, []), Token)).ShouldBeOfType<Ok<FileSearchView, IpcError>>().Value;

        view.Files.Select(file => file.LocalPath).ShouldBe([Path.Combine("/root", "a/here.jpg"), null]);
    }

    [Fact]
    public async Task bring_the_paging_the_name_and_the_term_into_range()
    {
        var store = new StubStore(new Ok<FileSearchPage, StoreError>(new FileSearchPage(0, [])));

        await new FileSearchQuery(store).HandleAsync(new SearchFiles(new string('x', 300), 1, 2, [Guid.Empty], FileSearchOrder.Category, true, -1, 500, new string('y', 300)), Token);

        var asked = store.Asked.ShouldNotBeNull();
        (asked.Name.Length, asked.Term.Length, asked.Skip, asked.Take, asked.Sort, asked.Descending, asked.LargerThan, asked.SmallerThan).ShouldBe((255, 255, 0, 100, FileSearchSort.Category, true, 1L, 2L));
        asked.TermIds.ShouldBe([new TermId(Guid.Empty)]);
    }

    [Fact]
    public async Task pass_the_account_modified_time_and_image_extensions_to_the_store()
    {
        var store = new StubStore(new Ok<FileSearchPage, StoreError>(new FileSearchPage(0, [])));
        var account = Guid.NewGuid();
        var from = DateTimeOffset.UnixEpoch;

        await new FileSearchQuery(store).HandleAsync(new SearchFiles("", null, null, [], AccountId: account, ModifiedFrom: from, ModifiedBefore: from.AddDays(1), ImagesOnly: true), Token);

        var asked = store.Asked.ShouldNotBeNull();
        asked.Account.ShouldBe(Option.Some(new AccountId(account)));
        (asked.ModifiedFrom, asked.ModifiedBefore).ShouldBe((Option.Some(from), Option.Some(from.AddDays(1))));
        asked.Extensions.ShouldBe(ImageExtensions.All);
    }

    [Fact]
    public async Task pass_the_folder_and_inside_word_choices_to_the_store()
    {
        var store = new StubStore(new Ok<FileSearchPage, StoreError>(new FileSearchPage(0, [])));

        await new FileSearchQuery(store).HandleAsync(new SearchFiles("spain", null, null, [], IncludeFolders: true, TermInsideWords: true), Token);

        var asked = store.Asked.ShouldNotBeNull();
        (asked.IncludeFolders, asked.TermInsideWords).ShouldBe((true, true));
    }

    [Fact]
    public async Task leave_the_new_filters_off_when_not_asked()
    {
        var store = new StubStore(new Ok<FileSearchPage, StoreError>(new FileSearchPage(0, [])));

        await new FileSearchQuery(store).HandleAsync(new SearchFiles("", null, null, []), Token);

        var asked = store.Asked.ShouldNotBeNull();
        (asked.Account, asked.ModifiedFrom, asked.ModifiedBefore).ShouldBe((Option.None<AccountId>(), Option.None<DateTimeOffset>(), Option.None<DateTimeOffset>()));
        asked.Extensions.ShouldBeEmpty();
        (asked.IncludeFolders, asked.TermInsideWords).ShouldBe((false, false));
    }

    [Fact]
    public async Task word_a_store_failure_for_the_user()
    {
        var store = new StubStore(new Fail<FileSearchPage, StoreError>(new StorageFailed("boom")));

        var result = await new FileSearchQuery(store).HandleAsync(new SearchFiles("", null, null, []), Token);

        result.ShouldBeOfType<Fail<FileSearchView, IpcError>>().Error.Value.ShouldBeOfType<HandlerFailed>().Message.ShouldContain("files");
    }

    private static FoundFile Found(string path, bool onDisk) => new(new ItemId(Guid.NewGuid()), new RelativePath(path), "/root", onDisk, 1, "account", [], Option.None<string>());

    private sealed class StubStore(Result<FileSearchPage, StoreError> reply) : IFileSearchStore
    {
        public FileSearchCriteria? Asked { get; private set; }

        public Task<Result<FileSearchPage, StoreError>> SearchAsync(FileSearchCriteria criteria, CancellationToken cancellationToken)
        {
            Asked = criteria;

            return Task.FromResult(reply);
        }

        public Task<Result<IReadOnlyDictionary<TermId, int>, StoreError>> CountFilesByTermAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
