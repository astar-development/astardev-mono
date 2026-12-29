using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.SyncEngine.TestsUnit;

public sealed class PhysicalLocalFileStoreShould : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"cloudsync-store-{Guid.NewGuid():N}");
    private readonly PhysicalLocalFileStore store = new(new UnixLocalIdentityReader());

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    [Fact]
    public async Task write_a_file_with_the_given_modified_time_and_no_temporary_file_left()
    {
        var modified = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        await using var content = new MemoryStream("data"u8.ToArray());

        var result = await store.WriteAsync(root, new RelativePath("a/b.txt"), content, modified, Token);

        var written = result.ShouldBeOfType<Ok<LocalSnapshot, ProviderError>>().Value;
        var fileSystem = new PhysicalLocalFileSystem(new UnixLocalIdentityReader());
        var listed = (await fileSystem.ListFilesAsync(root, written.Path, Token)).ShouldBeOfType<Ok<IReadOnlyList<LocalFile>, LocalObservationError>>().Value.ShouldHaveSingleItem();
        var hashed = (await fileSystem.FingerprintAsync(root, written.Path, Token)).ShouldBeOfType<Ok<ContentFingerprint, LocalObservationError>>().Value;
        written.ShouldBe(new LocalSnapshot(listed.Path, listed.Size, listed.ModifiedUtc, listed.Identity.ToNullable(), hashed));
        (await File.ReadAllTextAsync(Path.Combine(root, "a", "b.txt"), Token)).ShouldBe("data");
        File.GetLastWriteTimeUtc(Path.Combine(root, "a", "b.txt")).ShouldBe(modified.UtcDateTime);
        Directory.GetFiles(Path.Combine(root, "a")).Length.ShouldBe(1);
    }

    [Fact]
    public async Task fail_without_leaving_a_temporary_file_when_the_target_cannot_be_replaced()
    {
        Directory.CreateDirectory(Path.Combine(root, "a.txt"));
        await using var content = new MemoryStream("data"u8.ToArray());

        var result = await store.WriteAsync(root, new RelativePath("a.txt"), content, DateTimeOffset.UnixEpoch, Token);

        result.ShouldBeOfType<Fail<LocalSnapshot, ProviderError>>().Error.Value.ShouldBeOfType<Permanent>();
        Directory.GetFileSystemEntries(root).Select(Path.GetFileName).ShouldBe(["a.txt"]);
    }

    [Fact]
    public async Task report_a_transient_failure_without_leaving_a_temporary_file_when_the_source_stream_breaks()
    {
        await using var content = new BrokenStream();

        var result = await store.WriteAsync(root, new RelativePath("a.txt"), content, DateTimeOffset.UnixEpoch, Token);

        result.ShouldBeOfType<Fail<LocalSnapshot, ProviderError>>().Error.Value.ShouldBeOfType<Transient>().Message.ShouldBe("Connection reset by peer");
        Directory.GetFileSystemEntries(root).ShouldBeEmpty();
    }

    [Fact]
    public async Task move_a_single_file_into_a_folder_that_does_not_exist_yet()
    {
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "a.txt"), "data", Token);

        var result = store.MoveFolder(root, new RelativePath("a.txt"), new RelativePath("docs/b.txt"));

        result.ShouldBeOfType<Ok<Unit, ProviderError>>();
        File.Exists(Path.Combine(root, "a.txt")).ShouldBeFalse();
        (await File.ReadAllTextAsync(Path.Combine(root, "docs", "b.txt"), Token)).ShouldBe("data");
    }

    [Fact]
    public async Task never_move_a_single_file_over_another()
    {
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "a.txt"), "data", Token);
        await File.WriteAllTextAsync(Path.Combine(root, "b.txt"), "other", Token);

        var result = store.MoveFolder(root, new RelativePath("a.txt"), new RelativePath("b.txt"));

        result.ShouldBeOfType<Fail<Unit, ProviderError>>();
        (await File.ReadAllTextAsync(Path.Combine(root, "b.txt"), Token)).ShouldBe("other");
    }

    private sealed class BrokenStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("Connection reset by peer");

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw new IOException("Connection reset by peer");

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task refuse_a_path_that_leaves_the_root()
    {
        await using var content = new MemoryStream();

        var result = await store.WriteAsync(root, new RelativePath("../escape.txt"), content, DateTimeOffset.UnixEpoch, Token);

        result.ShouldBeOfType<Fail<LocalSnapshot, ProviderError>>().Error.Value.ShouldBeOfType<Permanent>();
        store.Exists(root, new RelativePath("../escape.txt")).ShouldBeFalse();
    }

    [Fact]
    public async Task name_the_help_link_in_the_failure_for_a_path_that_escapes_the_root()
        => (await store.DeleteAsync(root, new RelativePath("../escape.txt"), Content("a"), Token)).ShouldBeOfType<Fail<Unit, ProviderError>>().Error.Value.ShouldBeOfType<Permanent>().Message.ShouldContain(ErrorLinks.Root + "CS-SYNC-0012");

    [Theory]
    [InlineData(2, 0)]
    [InlineData(1, 1)]
    public async Task keep_a_file_whose_size_or_modified_time_differs_from_the_expected_content(long size, int secondsLater)
    {
        Directory.CreateDirectory(root);
        var full = Path.Combine(root, "a.txt");
        File.WriteAllText(full, "a");
        File.SetLastWriteTimeUtc(full, DateTime.UnixEpoch.AddSeconds(secondsLater));

        var result = await store.DeleteAsync(root, new RelativePath("a.txt"), Content("a") with { Size = size }, Token);

        result.ShouldBeOfType<Fail<Unit, ProviderError>>().Error.Value.ShouldBeOfType<Permanent>();
        File.Exists(full).ShouldBeTrue();
    }

    [Fact]
    public async Task keep_a_file_that_is_a_symbolic_link()
    {
        Directory.CreateDirectory(root);
        var target = Path.Combine(root, "target.txt");
        File.WriteAllText(target, "a");
        File.SetLastWriteTimeUtc(target, DateTime.UnixEpoch);
        var link = Path.Combine(root, "a.txt");
        File.CreateSymbolicLink(link, target);

        var result = await store.DeleteAsync(root, new RelativePath("a.txt"), Content("a"), Token);

        result.ShouldBeOfType<Fail<Unit, ProviderError>>().Error.Value.ShouldBeOfType<Permanent>();
        new FileInfo(link).LinkTarget.ShouldNotBeNull();
        File.Exists(target).ShouldBeTrue();
    }

    private static KnownSnapshot Content(string text) => new(new RelativePath("a.txt"), text.Length, DateTimeOffset.UnixEpoch, null, null);

    [Fact]
    public void refuse_to_open_a_path_that_leaves_the_root()
        => store.OpenRead(root, new RelativePath("../escape.txt")).ShouldBeOfType<Fail<Stream, ProviderError>>().Error.Value.ShouldBeOfType<Permanent>();

    [Fact]
    public void refuse_to_move_a_file_to_a_path_that_leaves_the_root()
        => store.Move(root, new RelativePath("a.txt"), new RelativePath("../escape.txt")).ShouldBeOfType<Fail<Unit, ProviderError>>().Error.Value.ShouldBeOfType<Permanent>();

    [Fact]
    public void report_a_locked_file_as_a_permanent_failure()
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "a.txt");
        File.WriteAllText(path, "x");
        using var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        store.OpenRead(root, new RelativePath("a.txt")).ShouldBeOfType<Fail<Stream, ProviderError>>().Error.Value.ShouldBeOfType<Permanent>();
    }

    [Fact]
    public void not_replace_a_file_when_moving()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "a.txt"), "a");
        File.WriteAllText(Path.Combine(root, "b.txt"), "b");

        var result = store.Move(root, new RelativePath("a.txt"), new RelativePath("b.txt"));

        result.ShouldBeOfType<Fail<Unit, ProviderError>>().Error.Value.ShouldBeOfType<Permanent>();
        File.ReadAllText(Path.Combine(root, "b.txt")).ShouldBe("b");
    }

    [Fact]
    public async Task treat_a_repeated_move_and_delete_as_done()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "a.txt"), "a");

        store.Move(root, new RelativePath("a.txt"), new RelativePath("x/b.txt")).ShouldBeOfType<Ok<Unit, ProviderError>>();
        store.Move(root, new RelativePath("a.txt"), new RelativePath("x/b.txt")).ShouldBeOfType<Ok<Unit, ProviderError>>();
        var moved = Content("a") with { ModifiedUtc = new DateTimeOffset(File.GetLastWriteTimeUtc(Path.Combine(root, "x", "b.txt")), TimeSpan.Zero) };
        (await store.DeleteAsync(root, new RelativePath("x/b.txt"), moved, Token)).ShouldBeOfType<Ok<Unit, ProviderError>>();
        (await store.DeleteAsync(root, new RelativePath("x/b.txt"), moved, Token)).ShouldBeOfType<Ok<Unit, ProviderError>>();
        File.Exists(Path.Combine(root, "x", "b.txt")).ShouldBeFalse();
    }

    [Fact]
    public async Task honour_cancellation_and_leave_nothing_behind()
    {
        Directory.CreateDirectory(root);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await using var content = new MemoryStream("data"u8.ToArray());

        await Should.ThrowAsync<OperationCanceledException>(() => store.WriteAsync(root, new RelativePath("a.txt"), content, DateTimeOffset.UnixEpoch, cancelled.Token));

        Directory.GetFiles(root).ShouldBeEmpty();
    }
}
