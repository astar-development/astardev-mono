using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.SyncEngine.TestsUnit;

public sealed class RenameDetectionShould
{
    private static readonly DateTimeOffset Stamp = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly ItemId First = new(new Guid("00000000-0000-0000-0000-000000000001"));
    private static readonly ItemId Second = new(new Guid("00000000-0000-0000-0000-000000000002"));

    public static TheoryData<bool, string?, string?, string?, string?, long, long, int, int, bool> Rules => new()
    {
        { true, "id1", "id1", null, null, 10, 10, 0, 5, true },
        { true, "id1", "id1", null, null, 10, 99, 0, 5, false },
        { true, "id1", "id2", "h", "h", 10, 10, 0, 0, false },
        { true, null, null, "h", "h", 10, 10, 0, 0, true },
        { true, "id1", null, "h", "h", 10, 10, 0, 0, true },
        { true, null, null, "h", "h", 10, 11, 0, 0, false },
        { true, null, null, "h", "h", 10, 10, 0, 7, false },
        { true, null, null, "h", "g", 10, 10, 0, 0, false },
        { true, null, null, null, null, 10, 10, 0, 0, false },
        { true, null, null, "h", null, 10, 10, 0, 0, false },
        { false, "id1", "id1", null, null, 10, 99, 0, 5, true },
        { false, "id1", "id2", "h", "h", 10, 10, 0, 0, false },
        { false, null, null, "h", "h", 10, 10, 0, 0, false },
        { false, "id1", null, "h", "h", 10, 10, 0, 0, false }
    };

    [Theory]
    [MemberData(nameof(Rules))]
    public void apply_the_doc_04_rules(bool local, string? deletedIdentity, string? createdIdentity, string? deletedHash, string? createdHash, long deletedSize, long createdSize, int deletedSeconds, int createdSeconds, bool expected)
    {
        var deleted = new DeletedItem(First, Evidence("/a/f.txt", deletedSize, deletedSeconds, deletedHash, deletedIdentity));
        var created = Evidence("/b/f.txt", createdSize, createdSeconds, createdHash, createdIdentity);

        var renames = Detect(local, [deleted], [created]);

        (renames.Count == 1).ShouldBe(expected);
        if (expected) renames[0].ShouldBe(new DetectedRename(First, created.Path));
    }

    [Fact]
    public void match_a_fingerprint_whose_time_differs_only_below_storage_precision()
    {
        var deleted = new DeletedItem(First, Evidence("/a/f.txt", 10, 0, "h", null));
        var moved = Evidence("/b/f.txt", 10, 0, "h", null) with { ModifiedUtc = Stamp.AddTicks(999) };

        RenameDetector.DetectLocal([deleted], [moved]).ShouldBe([new DetectedRename(First, moved.Path)]);
    }

    [Fact]
    public void prefer_identity_over_fingerprint()
    {
        var deleted = new DeletedItem(First, Evidence("/a/f.txt", 10, 0, "h", "dev1:ino1"));
        var sameIdentity = Evidence("/b/f.txt", 10, 0, "edited", "dev1:ino1");
        var sameFingerprint = Evidence("/c/f.txt", 10, 0, "h", null);

        var renames = RenameDetector.DetectLocal([deleted], [sameFingerprint, sameIdentity]);

        renames.ShouldBe([new DetectedRename(First, sameIdentity.Path)]);
    }

    [Fact]
    public void not_trust_a_reused_identity_with_a_different_size()
    {
        var deleted = new DeletedItem(First, Evidence("/a/f.txt", 10, 0, "h", "dev1:ino1"));

        RenameDetector.DetectLocal([deleted], [Evidence("/b/g.txt", 99, 0, "other", "dev1:ino1")]).ShouldBeEmpty();
    }

    [Fact]
    public void not_trust_an_identity_from_another_device()
    {
        var deleted = new DeletedItem(First, Evidence("/a/f.txt", 10, 0, "h", "dev1:ino1"));

        RenameDetector.DetectLocal([deleted], [Evidence("/b/f.txt", 10, 0, "h", "dev2:ino1")]).ShouldBeEmpty();
    }

    [Fact]
    public void prefer_a_missed_rename_to_a_false_rename()
    {
        var deleted = new DeletedItem(First, Evidence("/a/f.txt", 10, 0, "h", null));
        var lookalikes = new[] { Evidence("/b/f.txt", 10, 0, "h", null), Evidence("/c/f.txt", 10, 0, "h", null) };

        RenameDetector.DetectLocal([deleted], lookalikes).ShouldBeEmpty();
        RenameDetector.DetectLocal([deleted], [Evidence("/b/f.txt", 10, 0, null, null)]).ShouldBeEmpty();
        RenameDetector.DetectLocal([deleted], [Evidence("/b/f.txt", 10, 3, "other", null)]).ShouldBeEmpty();
    }

    [Fact]
    public void leave_two_deletes_matching_one_create_unpaired()
    {
        var deletes = new[]
        {
            new DeletedItem(First, Evidence("/a/f.txt", 10, 0, "h", null)),
            new DeletedItem(Second, Evidence("/a/g.txt", 10, 0, "h", null))
        };

        RenameDetector.DetectLocal(deletes, [Evidence("/b/f.txt", 10, 0, "h", null)]).ShouldBeEmpty();
    }

    [Fact]
    public void leave_two_creates_with_one_identity_unpaired()
    {
        var deleted = new DeletedItem(First, Evidence("/a/f.txt", 10, 0, null, "id1"));
        var creates = new[] { Evidence("/b/f.txt", 10, 0, null, "id1"), Evidence("/c/f.txt", 10, 0, null, "id1") };

        RenameDetector.DetectRemote([deleted], creates).ShouldBeEmpty();
    }

    [Fact]
    public void pair_independent_renames_in_one_pass()
    {
        var deletes = new[]
        {
            new DeletedItem(First, Evidence("/a/f.txt", 10, 0, null, "id1")),
            new DeletedItem(Second, Evidence("/a/g.txt", 20, 0, null, "id2"))
        };
        var creates = new[] { Evidence("/b/g.txt", 20, 0, null, "id2"), Evidence("/b/f.txt", 10, 0, null, "id1") };

        var renames = RenameDetector.DetectRemote(deletes, creates);

        renames.ShouldBe([new DetectedRename(First, new RelativePath("/b/f.txt")), new DetectedRename(Second, new RelativePath("/b/g.txt"))], ignoreOrder: true);
    }

    [Fact]
    public void not_pair_a_delete_and_create_at_the_same_path()
    {
        var deleted = new DeletedItem(First, Evidence("/a/f.txt", 10, 0, "h", null));

        RenameDetector.DetectLocal([deleted], [Evidence("/a/f.txt", 10, 0, "h", null)]).ShouldBeEmpty();
    }

    [Fact]
    public void yield_nothing_when_either_list_is_empty()
    {
        var deleted = new DeletedItem(First, Evidence("/a/f.txt", 10, 0, "h", null));

        RenameDetector.DetectLocal([deleted], []).ShouldBeEmpty();
        RenameDetector.DetectLocal([], [Evidence("/b/f.txt", 10, 0, "h", null)]).ShouldBeEmpty();
    }

    [Fact]
    public void list_identity_pairs_before_fingerprint_pairs_each_in_delete_order()
    {
        var deletes = new[]
        {
            Deleted(1, Evidence("/a/1", 1, 0, "h1", null)),
            Deleted(2, Evidence("/a/2", 2, 0, null, "id2")),
            Deleted(3, Evidence("/a/3", 3, 0, "h3", null)),
            Deleted(4, Evidence("/a/4", 4, 0, null, "id4"))
        };
        var creates = new[] { Evidence("/b/4", 4, 0, null, "id4"), Evidence("/b/3", 3, 0, "h3", null), Evidence("/b/2", 2, 0, null, "id2"), Evidence("/b/1", 1, 0, "h1", null) };

        RenameDetector.DetectLocal(deletes, creates).Select(rename => rename.To.Value).ShouldBe(["/b/2", "/b/4", "/b/1", "/b/3"]);
    }

    [Fact]
    public void offer_items_left_ambiguous_by_identity_to_the_fingerprint_pass()
    {
        var deleted = new DeletedItem(First, Evidence("/a/f.txt", 10, 0, "h", "id1"));
        var creates = new[] { Evidence("/b/f.txt", 10, 0, "x", "id1"), Evidence("/c/f.txt", 10, 0, "y", "id1"), Evidence("/d/f.txt", 10, 0, "h", null) };

        RenameDetector.DetectLocal([deleted], creates).ShouldBe([new DetectedRename(First, new RelativePath("/d/f.txt"))]);
    }

    [Fact]
    public void leave_two_identical_creates_unpaired()
    {
        var deleted = new DeletedItem(First, Evidence("/a/f.txt", 10, 0, "h", null));

        RenameDetector.DetectLocal([deleted], [Evidence("/b/f.txt", 10, 0, "h", null), Evidence("/b/f.txt", 10, 0, "h", null)]).ShouldBeEmpty();
    }

    [Fact]
    public void leave_a_create_matched_by_one_delete_of_two_candidates_unpaired()
    {
        var deletes = new[] { Deleted(1, Evidence("/a/1", 10, 0, "h", null)), Deleted(2, Evidence("/b/shared", 10, 0, "h", null)) };

        // The second delete cannot pair with the create at its own path, so it only competes for the other one.
        RenameDetector.DetectLocal(deletes, [Evidence("/b/shared", 10, 0, "h", null), Evidence("/b/other", 10, 0, "h", null)]).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void read_the_creates_a_fixed_number_of_times_however_many_deletes_there_are(bool local)
    {
        var deletes = Enumerable.Range(1, 200).Select(index => Deleted(index, Evidence($"/a/{index}", index, 0, null, $"id{index}"))).ToList();
        var creates = new CountingList<RenameEvidence>([.. Enumerable.Range(1, 200).Select(index => Evidence($"/b/{index}", index, 0, null, $"id{index}"))]);

        Detect(local, deletes, creates).Count.ShouldBe(200);

        creates.Reads.ShouldBeLessThanOrEqualTo(3 * creates.Count);
    }

    // A scale check, not a stopwatch: dictionary pairing takes well under a second here, comparing every delete with every create and then counting the pairs takes many minutes.
    [Theory]
    [InlineData("identity")]
    [InlineData("fingerprint")]
    [InlineData("identical content under other identities")]
    public async Task pair_a_move_of_a_hundred_thousand_files_without_comparing_every_delete_with_every_create(string evidence)
    {
        var identical = evidence == "identical content under other identities";
        var deletes = Enumerable.Range(1, 100_000).Select(index => Deleted(index, Evidence($"/a/{index}", identical ? 0 : index, 0, "h", evidence == "fingerprint" ? null : $"old{index}"))).ToList();
        var creates = Enumerable.Range(1, 100_000).Select(index => Evidence($"/b/{index}", identical ? 0 : index, 0, "h", evidence == "identity" ? $"old{index}" : identical ? $"new{index}" : null)).ToList();

        var renames = await Task.Run(() => RenameDetector.DetectLocal(deletes, creates), TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        renames.Count.ShouldBe(identical ? 0 : 100_000);
    }

    private static DeletedItem Deleted(int id, RenameEvidence evidence) => new(new ItemId(new Guid(id, 0, 0, new byte[8])), evidence);

    private static IReadOnlyList<DetectedRename> Detect(bool local, IReadOnlyList<DeletedItem> deleted, IReadOnlyList<RenameEvidence> created)
        => local ? RenameDetector.DetectLocal(deleted, created) : RenameDetector.DetectRemote(deleted, created);

    private static RenameEvidence Evidence(string path, long size, int seconds, string? hash, string? identity)
        => new(new RelativePath(path), size, Stamp.AddSeconds(seconds), hash is null ? null : new ContentFingerprint(hash), identity);
}
