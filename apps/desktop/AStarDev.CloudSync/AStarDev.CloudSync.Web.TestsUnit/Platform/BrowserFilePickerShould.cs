using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Web.Platform;
using Microsoft.AspNetCore.Components.Forms;

namespace AStarDev.CloudSync.Web.TestsUnit.Platform;

public sealed class BrowserFilePickerShould
{
    private static CancellationToken Token => Xunit.TestContext.Current.CancellationToken;

    [Fact]
    public async Task return_no_path_when_no_file_was_offered()
        => (await new BrowserFilePicker().PickOpenFileAsync("Import", Token)).ShouldBeNull();

    [Fact]
    public async Task upload_the_offered_file_to_a_temporary_copy_and_delete_it_afterwards()
    {
        var picker = new BrowserFilePicker();
        string? path = null;
        string? content = null;

        await picker.OfferAsync(new FakeBrowserFile([.. "{\"a\":1}"u8]), async () =>
        {
            path = await picker.PickOpenFileAsync("Import", Token);
            content = await File.ReadAllTextAsync(path!, Token);
        });

        content.ShouldBe("{\"a\":1}");
        File.Exists(path.ShouldNotBeNull()).ShouldBeFalse();
        (await picker.PickOpenFileAsync("Import", Token)).ShouldBeNull();
    }

    [Fact]
    public async Task give_a_file_over_the_import_limit_its_size_without_uploading_it()
    {
        var picker = new BrowserFilePicker();
        var file = new FakeBrowserFile([], ClassificationTransferLimits.MaxImportSize + 1L);
        long size = 0;

        await picker.OfferAsync(file, async () => size = new FileInfo((await picker.PickOpenFileAsync("Import", Token))!).Length);

        size.ShouldBe(ClassificationTransferLimits.MaxImportSize + 1L);
        file.Opened.ShouldBeFalse();
    }

    private sealed class FakeBrowserFile(byte[] content, long? size = null) : IBrowserFile
    {
        public bool Opened { get; private set; }

        public string Name => "classifications.json";

        public DateTimeOffset LastModified => DateTimeOffset.UnixEpoch;

        public long Size => size ?? content.Length;

        public string ContentType => "application/json";

        public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default)
        {
            Opened = true;

            return new MemoryStream(content);
        }
    }
}
