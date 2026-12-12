using AStarDev.PhotoManager.Application;

namespace AStarDev.PhotoManager.TestsUnit.Application;

public sealed class MemoriesLaunchShould
{
    [Fact]
    public void start_the_photo_manager_on_the_memories_with_an_argument_list_and_no_shell()
    {
        var start = MemoriesLaunch.StartInfo("/opt/astardev/astardev-photomanager");

        (start.FileName, start.UseShellExecute).ShouldBe(("/opt/astardev/astardev-photomanager", false));
        start.ArgumentList.ShouldBe(["--show", "memories"]);
    }

    [Theory]
    [InlineData(new[] { "--show", "memories" }, true)]
    [InlineData(new[] { "--verbose", "--show", "memories" }, true)]
    [InlineData(new[] { "--show" }, false)]
    [InlineData(new[] { "--show", "photos" }, false)]
    [InlineData(new string[0], false)]
    public void know_when_it_was_asked_to_show_the_memories(string[] args, bool shows) => MemoriesLaunch.ShowsMemories(args).ShouldBe(shows);
}
