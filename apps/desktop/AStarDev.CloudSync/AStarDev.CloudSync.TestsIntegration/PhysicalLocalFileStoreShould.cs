using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.TestsIntegration;

public sealed class PhysicalLocalFileStoreShould : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("cloudsync-store-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(1024 * 1024)]
    [InlineData((5 * 1024 * 1024 / 2) + 7)]
    public async Task write_every_byte_of_a_download_that_arrives_in_small_reads(int size)
    {
        var content = Enumerable.Range(0, size).Select(index => (byte)(index % 251)).ToArray();

        var written = await new PhysicalLocalFileStore(new UnixLocalIdentityReader()).WriteAsync(root, new RelativePath("docs/file.bin"), new TricklingStream(content), DateTimeOffset.UtcNow, Token);

        written.ShouldBeOfType<Ok<LocalSnapshot, ProviderError>>().Value.Fingerprint.ShouldBe(await PhysicalLocalFileSystem.HashAsync(Path.Combine(root, "docs/file.bin"), Token));
        (await File.ReadAllBytesAsync(Path.Combine(root, "docs/file.bin"), Token)).ShouldBe(content);
        Directory.GetFiles(Path.Combine(root, "docs")).ShouldBe([Path.Combine(root, "docs/file.bin")]);
    }

    [Fact]
    public async Task stop_writing_when_cancelled()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(async () => await new PhysicalLocalFileStore(new UnixLocalIdentityReader()).WriteAsync(root, new RelativePath("file.bin"), new MemoryStream(new byte[16]), DateTimeOffset.UtcNow, cancelled.Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("./")]
    [InlineData("docs/..")]
    [InlineData("..")]
    public void never_remove_the_root_or_anything_outside_it(string path)
    {
        var inner = Directory.CreateDirectory(Path.Combine(root, "outer", "inner")).FullName;

        new PhysicalLocalFileStore(new UnixLocalIdentityReader()).RemoveEmptyFolder(inner, new RelativePath(path)).ShouldBeOfType<Ok<Unit, ProviderError>>();

        Directory.Exists(inner).ShouldBeTrue();
    }

    [Fact]
    public void never_remove_an_empty_folder_given_by_an_absolute_path_outside_the_root()
    {
        var inner = Directory.CreateDirectory(Path.Combine(root, "inner")).FullName;
        var other = Directory.CreateDirectory(Path.Combine(root, "other")).FullName;

        new PhysicalLocalFileStore(new UnixLocalIdentityReader()).RemoveEmptyFolder(inner, new RelativePath(other)).ShouldBeOfType<Ok<Unit, ProviderError>>();

        Directory.Exists(other).ShouldBeTrue();
    }

    [Theory]
    [InlineData("link")]
    [InlineData("link/")]
    [InlineData("link/empty")]
    public void never_remove_a_symbolic_link_or_a_folder_reached_through_one(string path)
    {
        var inner = Directory.CreateDirectory(Path.Combine(root, "inner")).FullName;
        var outside = Directory.CreateDirectory(Path.Combine(root, "outside")).FullName;
        if (path == "link/empty") Directory.CreateDirectory(Path.Combine(outside, "empty"));
        Directory.CreateSymbolicLink(Path.Combine(inner, "link"), outside);

        new PhysicalLocalFileStore(new UnixLocalIdentityReader()).RemoveEmptyFolder(inner, new RelativePath(path)).ShouldBeOfType<Ok<Unit, ProviderError>>();

        new DirectoryInfo(Path.Combine(inner, "link")).LinkTarget.ShouldBe(outside);
        Directory.Exists(Path.Combine(root, path == "link/empty" ? "outside/empty" : "outside")).ShouldBeTrue();
    }

    [Fact]
    public async Task remove_only_an_empty_folder_and_never_a_file()
    {
        Directory.CreateDirectory(Path.Combine(root, "empty"));
        Directory.CreateDirectory(Path.Combine(root, "full"));
        await File.WriteAllTextAsync(Path.Combine(root, "full", ".directory"), string.Empty, Token);
        var store = new PhysicalLocalFileStore(new UnixLocalIdentityReader());

        foreach (var path in (string[])["empty", "full", "full/.directory", "missing"])
            store.RemoveEmptyFolder(root, new RelativePath(path)).ShouldBeOfType<Ok<Unit, ProviderError>>();

        Directory.Exists(Path.Combine(root, "empty")).ShouldBeFalse();
        File.Exists(Path.Combine(root, "full", ".directory")).ShouldBeTrue();
    }

    private sealed class TricklingStream(byte[] content) : MemoryStream(content)
    {
        private const int ReadSize = 1000;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => base.ReadAsync(buffer[..Math.Min(buffer.Length, ReadSize)], cancellationToken);
    }
}
