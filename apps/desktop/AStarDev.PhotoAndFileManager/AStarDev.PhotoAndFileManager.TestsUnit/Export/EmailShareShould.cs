using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Export;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.Wallpaper;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Export;

public sealed class EmailShareShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

    private readonly string folder = Path.Combine(Path.GetTempPath(), $"email-{Guid.NewGuid():N}");
    private readonly FakeProcessRunner runner = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void attach_each_file_to_xdg_email_with_the_subject()
        => EmailShare.Arguments("Spain 2024", ["/tmp/a b.jpg", "/tmp/c.jpg"]).ShouldBe(["--utf8", "--subject", "Spain 2024", "--attach", "/tmp/a b.jpg", "--attach", "/tmp/c.jpg"]);

    [Theory]
    [InlineData(EmailShare.WarnBytes, false)]
    [InlineData(EmailShare.WarnBytes + 1, true)]
    public void warn_only_above_twenty_megabytes(long bytes, bool tooBig) => new EmailDraft("Spain", [], bytes, []).TooBig.ShouldBe(tooBig);

    [Fact]
    public async Task export_resized_and_stripped_files_and_open_the_email_client_with_them()
    {
        var share = new EmailShare(new PhotoExporter(English), runner, folder);

        var draft = (await share.PrepareAsync([Photo()], "Spain", new ExportOptions("ignored", ZipName: "ignored", LongEdge: 1080, KeepFolders: true), Token))
            .ShouldBeOfType<Ok<EmailDraft, string>>().Value;
        _ = await share.SendAsync(draft, Token);

        var file = draft.Files.ShouldHaveSingleItem();
        Path.GetFileName(file).ShouldBe("full-exif.jpg");
        File.Exists(file).ShouldBeTrue();
        Path.GetDirectoryName(Path.GetDirectoryName(file)).ShouldBe(folder);
        draft.Bytes.ShouldBe(new FileInfo(file).Length);
        runner.Runs.ShouldHaveSingleItem().ShouldBe(("xdg-email", (IReadOnlyList<string>)["--utf8", "--subject", "Spain", "--attach", file]), new RunComparer());
    }

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    private Photo Photo()
    {
        var path = Path.Combine(folder, "source", "full-exif.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Copy(PhotoMetadataReaderShould.Fixture("full-exif.jpg"), path);

        return new Photo { ItemId = Guid.NewGuid(), RelativePath = "holiday/full-exif.jpg", LocalPath = path, Orientation = 6 };
    }

    private sealed class RunComparer : IEqualityComparer<(string Program, IReadOnlyList<string> Arguments)>
    {
        public bool Equals((string Program, IReadOnlyList<string> Arguments) x, (string Program, IReadOnlyList<string> Arguments) y)
            => x.Program == y.Program && x.Arguments.SequenceEqual(y.Arguments);

        public int GetHashCode((string Program, IReadOnlyList<string> Arguments) obj) => obj.Program.GetHashCode(StringComparison.Ordinal);
    }
}
