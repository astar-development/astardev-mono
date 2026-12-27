using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using NSubstitute;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Classification;

public sealed class UserFileTagsQueryShould
{
    private readonly IFileClassificationStore links = Substitute.For<IFileClassificationStore>();
    private readonly IDatabaseState state = Substitute.For<IDatabaseState>();

    [Fact]
    public async Task RefuseInRecoveryModeWithoutReading()
    {
        state.Mode.Returns(DatabaseMode.Recovery);

        var result = await new UserFileTagsQuery(links, state).HandleAsync(new ListUserFileTags(), TestContext.Current.CancellationToken);

        result.ShouldBeOfType<Fail<UserFileTagsView, IpcError>>().Error.Value.ShouldBeOfType<HandlerFailed>();
        links.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ReportAStoreFailureAndNeverAskForMoreThanFitsOneMessage()
    {
        state.Mode.Returns(DatabaseMode.Normal);
        links.ListUserLinksAsync(Arg.Any<Option<UserFileLink>>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(new Fail<UserFileLinksPage, ClassificationError>(new StorageFailed("disk")));

        var result = await new UserFileTagsQuery(links, state).HandleAsync(new ListUserFileTags(Take: int.MaxValue), TestContext.Current.CancellationToken);

        result.ShouldBeOfType<Fail<UserFileTagsView, IpcError>>().Error.Value.ShouldBeOfType<HandlerFailed>();
        await links.Received(1).ListUserLinksAsync(Arg.Any<Option<UserFileLink>>(), UserFileTagsQuery.MaxTake, Arg.Any<CancellationToken>());
    }
}
