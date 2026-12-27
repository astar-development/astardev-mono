using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using NSubstitute;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Classification;

public sealed class KeptClassificationQueryShould
{
    private readonly IKeptClassificationStore store = Substitute.For<IKeptClassificationStore>();
    private readonly IDatabaseState state = Substitute.For<IDatabaseState>();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private KeptClassificationQuery Query => new(store, state);

    [Fact]
    public async Task refuse_in_recovery_mode_without_reading()
    {
        state.Mode.Returns(DatabaseMode.Recovery);

        Message(await Query.HandleAsync(new GetClassificationTerms(), Token)).ShouldContain("recovery mode");
        Message(await Query.HandleAsync(new ListUserFileTags(), Token)).ShouldContain("recovery mode");

        store.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task answer_as_the_server_does_for_an_unknown_request_when_there_are_no_classifications()
    {
        store.ListTermsAsync(0, 0, Token).ReturnsForAnyArgs(new Ok<Option<KeptTermsPage>, StoreError>(Option.None<KeptTermsPage>()));
        store.ListUserTagsAsync(Option.None<KeptTag>(), 0, Token).ReturnsForAnyArgs(new Ok<Option<KeptTagsPage>, StoreError>(Option.None<KeptTagsPage>()));

        Message(await Query.HandleAsync(new GetClassificationTerms(), Token)).ShouldBe("No handler is mapped for 'GetClassificationTerms'.");
        Message(await Query.HandleAsync(new ListUserFileTags(), Token)).ShouldBe("No handler is mapped for 'ListUserFileTags'.");
    }

    [Fact]
    public async Task report_a_store_failure_and_never_ask_for_more_than_fits_one_message()
    {
        store.ListTermsAsync(0, 0, Token).ReturnsForAnyArgs(new Fail<Option<KeptTermsPage>, StoreError>(new StorageFailed("disk")));
        store.ListUserTagsAsync(Option.None<KeptTag>(), 0, Token).ReturnsForAnyArgs(new Fail<Option<KeptTagsPage>, StoreError>(new StorageFailed("disk")));

        Message(await Query.HandleAsync(new GetClassificationTerms(-1, int.MaxValue), Token)).ShouldNotStartWith("No handler");
        Message(await Query.HandleAsync(new ListUserFileTags(Take: int.MaxValue), Token)).ShouldNotStartWith("No handler");

        await store.Received(1).ListTermsAsync(0, KeptClassificationQuery.MaxTerms, Arg.Any<CancellationToken>());
        await store.Received(1).ListUserTagsAsync(Arg.Any<Option<KeptTag>>(), KeptClassificationQuery.MaxTags, Arg.Any<CancellationToken>());
    }

    private static string Message<T>(Result<T, IpcError> answer) => answer.ShouldBeOfType<Fail<T, IpcError>>().Error.Value.ShouldBeOfType<HandlerFailed>().Message;
}
