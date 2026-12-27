using AStarDev.FunctionalParadigm;

namespace AStarDev.Desktop.WindowPlacement.TestsUnit;

public sealed class PlacementFileShould : IDisposable
{
    private static readonly SavedPlacement Saved = new("DP-1", -20, 80, 1024.5, 700, true);

    private readonly string folder = Directory.CreateTempSubdirectory("placement").FullName;

    private string FilePath => Path.Combine(folder, "app", "window-placement.json");

    public void Dispose() => Directory.Delete(folder, true);

    [Fact]
    public void read_back_what_it_wrote_and_leave_no_other_file()
    {
        PlacementFile.Write(FilePath, Saved).ShouldBeOfType<Success<Unit>>();
        PlacementFile.Write(FilePath, Saved with { IsMaximised = false }).ShouldBeOfType<Success<Unit>>();

        PlacementFile.Read(FilePath).ShouldBe(new Success<Option<SavedPlacement>>(Option.Some(Saved with { IsMaximised = false })));
        Directory.GetFiles(Path.GetDirectoryName(FilePath)!).ShouldBe([FilePath]);
    }

    [Fact]
    public void read_nothing_when_there_is_no_file()
        => PlacementFile.Read(FilePath).ShouldBe(new Success<Option<SavedPlacement>>(Option.None<SavedPlacement>()));

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{ not json")]
    [InlineData("{}")]
    [InlineData("""{"Monitor":"DP-1","X":1,"Y":1,"Width":"NaN","Height":700,"IsMaximised":false}""")]
    [InlineData("""{"Monitor":"DP-1","X":1,"Y":1,"Width":0,"Height":700,"IsMaximised":false}""")]
    [InlineData("""{"Monitor":"DP-1","X":1,"Y":1,"Width":1024,"Height":-5,"IsMaximised":false}""")]
    [InlineData("""{"Monitor":"DP-1","X":1,"Y":1,"Width":1e300,"Height":700,"IsMaximised":false}""")]
    [InlineData("""{"Monitor":"DP-1","X":2147483647,"Y":1,"Width":1024,"Height":700,"IsMaximised":false}""")]
    [InlineData("""{"Monitor":"DP-1","X":1,"Y":-2147483648,"Width":1024,"Height":700,"IsMaximised":false}""")]
    public void fail_on_content_that_is_not_a_placement(string content)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, content);

        PlacementFile.Read(FilePath).ShouldBeOfType<Failure<Option<SavedPlacement>>>();
    }

    [Fact]
    public void fail_when_the_folder_cannot_be_made()
    {
        File.WriteAllText(Path.Combine(folder, "app"), "a file, not a folder");

        PlacementFile.Write(FilePath, Saved).ShouldBeOfType<Failure<Unit>>();
    }
}
