using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.IPC.TestsUnit.Search;

public sealed class DuplicateMessagesShould
{
    [Fact]
    public void RoundTrip()
    {
        var account = Guid.NewGuid();
        var item = Guid.NewGuid();
        var term = Guid.NewGuid();
        var copy = new DuplicateCopyView(item, "a/b.jpg", "/root/a/b.jpg", ["Photo"], "lake");

        var query = Wire(new GetDuplicateGroups(20, 10, 5, TermIds: [term], SmallerThan: 4096, Term: "paris"));
        var groups = Wire(new DuplicateGroupsView(3, 300, 7, [new DuplicateGroupView(account, "ada", 100, "hash", 3, 200, [copy])]));
        var copiesQuery = Wire(new GetDuplicateCopies(account, 100, "hash", 5, 50));
        var copies = Wire(new DuplicateCopiesView(3, [copy]));

        (query.Skip, query.Take, query.CopyTake).ShouldBe((20, 10, 5));
        query.TermIds.ShouldBe([term]);
        (query.SmallerThan, query.Term).ShouldBe((4096L, "paris"));
        (groups.Total, groups.WastedBytes, groups.UnhashedFiles).ShouldBe((3, 300L, 7));
        var group = groups.Groups.ShouldHaveSingleItem();
        (group.AccountId, group.AccountName, group.Size, group.Hash, group.CopyCount, group.WastedBytes).ShouldBe((account, "ada", 100L, "hash", 3, 200L));
        Same(group.Copies.ShouldHaveSingleItem(), copy);
        (copiesQuery.AccountId, copiesQuery.Size, copiesQuery.Hash, copiesQuery.Skip, copiesQuery.Take).ShouldBe((account, 100L, "hash", 5, 50));
        copies.Total.ShouldBe(3);
        Same(copies.Copies.ShouldHaveSingleItem(), copy);
        copy.ToString().ShouldNotContain("a/b.jpg");
    }

    private static void Same(DuplicateCopyView read, DuplicateCopyView expected)
    {
        (read.ItemId, read.Path, read.LocalPath, read.Term).ShouldBe((expected.ItemId, expected.Path, expected.LocalPath, expected.Term));
        read.Categories.ShouldBe(expected.Categories);
    }

    private static T Wire<T>(T message) => IpcJson.FromElement<T>(IpcJson.ToElement(message).ShouldSucceed()).ShouldSucceed();
}
