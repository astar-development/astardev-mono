namespace AStarDev.Repository.TestsArchitecture;

public sealed class LineLengthArchitectureTestsShouldEnsure
{
    private static readonly string Words = string.Join(' ', Enumerable.Repeat("word", 100));

    [Fact]
    public void no_tracked_line_is_longer_than_300_characters() =>
        LongLineScanner.ScanRepository().ShouldBeEmpty("Break each line listed at the last space before column 300");

    [Fact]
    public void a_301_character_line_is_reported_with_its_file_and_line() =>
        LongLineScanner.Scan("src/Sample.cs", $"short line\r\n{Words[..301]}\n").ShouldBe(["src/Sample.cs:2"]);

    [Fact]
    public void a_300_character_line_is_allowed() =>
        LongLineScanner.Scan("src/Sample.cs", Words[..300]).ShouldBeEmpty();

    [Fact]
    public void a_long_line_with_no_space_before_column_300_is_allowed() =>
        LongLineScanner.Scan("README.md", "    https://example.com/" + new string('a', 400) + " tail").ShouldBeEmpty();

    [Fact]
    public void binary_content_is_skipped() =>
        LongLineScanner.Scan("logo.png", "\0" + Words).ShouldBeEmpty();

    [Theory]
    [InlineData("apps/App/Database/Migrations/20260101_Initial.cs")]
    [InlineData("apps/App/Database/Migrations/20260101_Initial.Designer.cs")]
    [InlineData("apps/App/Views/MainView.g.cs")]
    [InlineData("apps/App/obj/Debug/Generated.txt")]
    [InlineData("apps/App/bin/Release/App.deps.json")]
    [InlineData("apps/App/Localisation/Strings/en-GB/Activity.json")]
    [InlineData("apps/App/packages.lock.json")]
    [InlineData("apps/App/yarn.lock")]
    [InlineData("apps/App.TestsIntegration/Fixtures/graph-delta.json")]
    [InlineData("apps/App/wwwroot/logo.svg")]
    public void exempt_paths_are_skipped(string path) =>
        LongLineScanner.IsExempt(Path.GetTempPath(), path).ShouldBeTrue();

    [Theory]
    [InlineData("apps/App/Program.cs")]
    [InlineData("apps/App/Views/MainView.axaml")]
    [InlineData("apps/App.TestsIntegration/Fixtures/DatabaseFixture.cs")]
    [InlineData("apps/App/appsettings.json")]
    [InlineData("docs/architecture/index.md")]
    public void source_and_doc_paths_are_scanned(string path) =>
        LongLineScanner.IsExempt(Path.GetTempPath(), path).ShouldBeFalse();
}
