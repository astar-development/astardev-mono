using System.Text.RegularExpressions;
using AStarDev.Web.Errors;

namespace AStarDev.Web.TestsUnit.Errors;

public partial class GivenTheErrorCatalog
{
    [Fact]
    public void when_cloudsync_defines_a_code_then_the_website_has_an_entry_for_it()
    {
        var defined = DefinedCodes();

        defined.ShouldNotBeEmpty();
        defined.Except(ErrorCatalog.All.Select(entry => entry.Code)).ShouldBeEmpty("add each of these to ErrorCatalog");
    }

    [Fact]
    public void when_the_entries_are_read_then_each_code_appears_once_with_all_its_text()
    {
        ErrorCatalog.All.Select(entry => entry.Code).ShouldBeUnique();
        ErrorCatalog.All.ShouldAllBe(entry => !string.IsNullOrWhiteSpace(entry.Title) && !string.IsNullOrWhiteSpace(entry.Description) && !string.IsNullOrWhiteSpace(entry.Guidance));
    }

    [Fact]
    public void when_a_code_is_looked_up_in_another_case_then_its_entry_is_found()
        => ErrorCatalog.Find("cs-ui-0001").ShouldNotBeNull().Code.ShouldBe("CS-UI-0001");

    [Fact]
    public void when_an_unknown_code_is_looked_up_then_nothing_is_found()
        => ErrorCatalog.Find("CS-UI-9999").ShouldBeNull();

    // shortcut: finds codes written as whole string literals only, extend if a module ever builds its code text.
    private static List<string> DefinedCodes()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AStarDev.slnx")))
            directory = directory.Parent;

        directory.ShouldNotBeNull("AStarDev.slnx was not found above the test output directory");
        var cloudSync = Path.Combine(directory.FullName, "apps", "desktop", "AStarDev.CloudSync");

        return [.. Directory.EnumerateFiles(cloudSync, "*.cs", SearchOption.AllDirectories)
            .Where(file => IsProductSource(Path.GetRelativePath(cloudSync, file)))
            .SelectMany(file => CodeLiteral().Matches(File.ReadAllText(file)))
            .Select(match => match.Groups[1].Value)
            .Distinct()];
    }

    private static bool IsProductSource(string relativePath)
        => !relativePath.Split(Path.DirectorySeparatorChar).Any(segment => segment is "bin" or "obj" || segment.Contains(".Tests", StringComparison.Ordinal));

    [GeneratedRegex("\"(CS-[A-Z]{2,12}-[0-9]{4})\"")]
    private static partial Regex CodeLiteral();
}
