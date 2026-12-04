using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.IPC.TestsUnit.Search;

public sealed class DuplicateRemovalMessagesShould
{
    [Fact]
    public void RoundTrip()
    {
        var removal = Guid.NewGuid();
        var account = Guid.NewGuid();
        var item = Guid.NewGuid();

        var command = Wire(new RemoveDuplicateCopies(removal, [new DuplicateRemovalGroup(account, 100, "hash", [item])]));
        var query = Wire(new GetDuplicateRemoval(removal));
        var view = Wire(new DuplicateRemovalView([new DuplicateCopyRemovalView(item, "a/b.jpg", DuplicateRemovalOutcome.TrashFailed, "no trash")]));
        var support = Wire(new DuplicateRemovalSupportView(DuplicateRemovalSupport.TrashToolMissing));

        command.RemovalId.ShouldBe(removal);
        var group = command.Groups.ShouldHaveSingleItem();
        (group.AccountId, group.Size, group.Hash).ShouldBe((account, 100L, "hash"));
        group.ItemIds.ShouldBe([item]);
        query.RemovalId.ShouldBe(removal);
        var copy = view.Copies.ShouldHaveSingleItem();
        (copy.ItemId, copy.Path, copy.Outcome, copy.Detail).ShouldBe((item, "a/b.jpg", DuplicateRemovalOutcome.TrashFailed, "no trash"));
        copy.ToString().ShouldNotContain("a/b.jpg");
        support.Support.ShouldBe(DuplicateRemovalSupport.TrashToolMissing);
    }

    private static T Wire<T>(T message) => IpcJson.FromElement<T>(IpcJson.ToElement(message).ShouldSucceed()).ShouldSucceed();
}
