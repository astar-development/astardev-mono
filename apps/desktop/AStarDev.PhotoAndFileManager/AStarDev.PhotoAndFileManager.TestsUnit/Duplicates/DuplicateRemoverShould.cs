using System.Runtime.Versioning;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.Wallpaper;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Duplicates;

[SupportedOSPlatform("linux")]
public sealed class DuplicateRemoverShould : IDisposable
{
    private readonly TemporaryTrash files = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task move_the_chosen_copies_to_the_trash_and_leave_the_kept_one()
    {
        var keeper = files.Write("keep.pdf", "same");
        var first = files.Write("Backup/-a b; $(rm x).pdf", "same");
        var second = files.Write("Backup/two.pdf", "same");

        var results = await RemoveAsync(new SetRemoval(keeper, [first, second]));

        results.ShouldBe([new(first, RemovalOutcome.Removed, string.Empty), new(second, RemovalOutcome.Removed, string.Empty)]);
        files.Trashed.ShouldBe(["-a b; $(rm x).pdf", "two.pdf"]);
        (File.Exists(first), File.Exists(second), await File.ReadAllTextAsync(keeper, Token)).ShouldBe((false, false, "same"));
    }

    [Fact]
    public async Task leave_the_whole_set_alone_when_one_copy_changed_but_go_on_with_the_next_set()
    {
        var keeper = files.Write("keep.pdf", "same");
        var same = files.Write("one.pdf", "same");
        var changed = files.Write("two.pdf", "sane");
        var other = files.Write("other.pdf", "other");
        var otherCopy = files.Write("other copy.pdf", "other");

        var results = await RemoveAsync(new SetRemoval(keeper, [same, changed]), new SetRemoval(other, [otherCopy]));

        results.ShouldBe([new(same, RemovalOutcome.Changed, changed), new(changed, RemovalOutcome.Changed, changed), new(otherCopy, RemovalOutcome.Removed, string.Empty)]);
        files.Trashed.ShouldBe(["other copy.pdf"]);
    }

    [Fact]
    public async Task find_a_difference_past_the_first_block_and_a_longer_copy()
    {
        var content = new string('a', 1024 * 1024);
        var keeper = files.Write("keep.bin", content + "b");
        var late = files.Write("late.bin", content + "c");
        var longer = files.Write("longer.bin", content + "bb");
        var same = files.Write("same.bin", content + "b");

        (await RemoveAsync(new SetRemoval(keeper, [late]), new SetRemoval(keeper, [longer]), new SetRemoval(keeper, [same]))).Select(result => result.Outcome)
            .ShouldBe([RemovalOutcome.Changed, RemovalOutcome.Changed, RemovalOutcome.Removed]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task leave_a_set_alone_when_a_file_is_missing(bool keeperMissing)
    {
        var keeper = keeperMissing ? files.PathOf("gone.pdf") : files.Write("keep.pdf", "same");
        var copy = files.Write("copy.pdf", "same");
        var missing = files.PathOf("gone.pdf");

        var results = await RemoveAsync(new SetRemoval(keeper, keeperMissing ? [copy] : [copy, missing]));

        results.ShouldAllBe(result => result.Outcome == RemovalOutcome.Missing && result.Detail == missing);
        File.Exists(copy).ShouldBeTrue();
    }

    [Fact]
    public async Task leave_links_alone_however_they_lead_to_the_kept_copy()
    {
        var keeper = files.Write("real/keep.pdf", "same");
        var link = files.PathOf("link.pdf");
        _ = File.CreateSymbolicLink(link, keeper);
        _ = Directory.CreateSymbolicLink(files.PathOf("linked"), files.PathOf("real"));
        var throughFolder = files.PathOf("linked/keep.pdf");

        var results = await RemoveAsync(new SetRemoval(keeper, [link]), new SetRemoval(keeper, [throughFolder]), new SetRemoval(keeper, [keeper]));

        results.Select(result => result.Outcome).ShouldBe([RemovalOutcome.Link, RemovalOutcome.Link, RemovalOutcome.Link]);
        (await File.ReadAllTextAsync(keeper, Token)).ShouldBe("same");
        files.Trashed.ShouldBeEmpty();
    }

    [Fact]
    public async Task move_the_others_when_the_trash_refuses_one_of_three()
    {
        var keeper = files.Write("keep.pdf", "same");
        var first = files.Write("a.pdf", "same");
        var stuck = files.Write("b stuck.pdf", "same");
        var last = files.Write("c.pdf", "same");

        var results = await RemoveAsync(new SetRemoval(keeper, [first, stuck, last]));

        results.Select(result => result.Outcome).ShouldBe([RemovalOutcome.Removed, RemovalOutcome.Failed, RemovalOutcome.Removed]);
        results[1].Detail.ShouldContain("No trash on this drive");
        File.Exists(stuck).ShouldBeTrue();
        files.Trashed.ShouldBe(["a.pdf", "c.pdf"]);
    }

    [Fact]
    public async Task stop_moving_a_set_when_the_kept_copy_changes_after_the_comparison()
    {
        var keeper = files.Write("keep.pdf", "same");
        var first = files.Write("a edits.pdf", "same");
        var second = files.Write("b.pdf", "same");

        (await RemoveAsync(new SetRemoval(keeper, [first, second]))).ShouldBe([new(first, RemovalOutcome.Removed, string.Empty), new(second, RemovalOutcome.Changed, keeper)]);

        File.Exists(second).ShouldBeTrue();
    }

    [Fact]
    public async Task not_count_a_file_as_removed_while_it_is_still_in_its_folder()
    {
        var keeper = files.Write("keep.pdf", "same");
        var ignored = files.Write("ignored.pdf", "same");

        (await RemoveAsync(new SetRemoval(keeper, [ignored]))).ShouldHaveSingleItem().Outcome.ShouldBe(RemovalOutcome.Failed);
    }

    [Fact]
    public void say_whether_the_machine_has_a_trash()
    {
        files.Remover.CanTrash.ShouldBeTrue();
        new DuplicateRemover(new ProcessRunner(), NullLogger<DuplicateRemover>.Instance, "no-such-tool-for-the-photo-manager").CanTrash.ShouldBeFalse();
    }

    public void Dispose() => files.Dispose();

    private Task<IReadOnlyList<RemovalResult>> RemoveAsync(params SetRemoval[] sets) => files.Remover.RemoveAsync(sets, Token);
}
