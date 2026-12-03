using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.IPC.TestsUnit.Classification;

public sealed class ClassificationTransferMessagesShould
{
    private static byte[] FullPart => [.. Enumerable.Range(0, ClassificationTransferLimits.PartSize).Select(index => index % 2 == 0 ? (byte)0xFB : (byte)0xFF)];

    [Fact]
    public void fit_a_full_import_part_in_one_frame()
        => Fits(IpcJson.Encode(new CommandEnvelope(long.MaxValue, nameof(ImportClassification), new ImportClassification(Guid.NewGuid(), 127, 128, FullPart))));

    [Fact]
    public void fit_a_full_export_part_in_one_frame()
        => Fits(IpcJson.Encode(new ResponseEnvelope(long.MaxValue, new ClassificationExportPartView(FullPart, int.MaxValue))));

    private static void Fits(Result<byte[], IpcError> encoded)
        => encoded.ShouldBeOfType<Ok<byte[], IpcError>>().Value.Length.ShouldBeLessThan(FrameCodec.MaxFrameSize);
}
