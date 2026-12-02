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

        var written = await new PhysicalLocalFileStore().WriteAsync(root, new RelativePath("docs/file.bin"), new TricklingStream(content), DateTimeOffset.UtcNow, Token);

        written.ShouldBeOfType<Ok<Unit, ProviderError>>();
        (await File.ReadAllBytesAsync(Path.Combine(root, "docs/file.bin"), Token)).ShouldBe(content);
        Directory.GetFiles(Path.Combine(root, "docs")).ShouldBe([Path.Combine(root, "docs/file.bin")]);
    }

    [Fact]
    public async Task stop_writing_when_cancelled()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(async () => await new PhysicalLocalFileStore().WriteAsync(root, new RelativePath("file.bin"), new MemoryStream(new byte[16]), DateTimeOffset.UtcNow, cancelled.Token));
    }

    private sealed class TricklingStream(byte[] content) : MemoryStream(content)
    {
        private const int ReadSize = 1000;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => base.ReadAsync(buffer[..Math.Min(buffer.Length, ReadSize)], cancellationToken);
    }
}
