using AStarDev.PhotoAndFileManager.Application;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Application;

public sealed class MemoriesLaunchShould
{
    [Fact]
    public void start_the_photo_manager_on_the_memories_with_an_argument_list_and_no_shell()
    {
        var start = MemoriesLaunch.StartInfo(["/opt/astardev/astardev-photomanager"]);

        (start.FileName, start.UseShellExecute).ShouldBe(("/opt/astardev/astardev-photomanager", false));
        start.ArgumentList.ShouldBe(["--show", "memories"]);
    }

    [Fact]
    public void start_the_assembly_through_dotnet_when_run_by_dotnet()
    {
        var start = MemoriesLaunch.StartInfo(["/usr/lib64/dotnet/dotnet", "/opt/astardev/AStarDev.PhotoAndFileManager.dll"]);

        start.FileName.ShouldBe("/usr/lib64/dotnet/dotnet");
        start.ArgumentList.ShouldBe(["/opt/astardev/AStarDev.PhotoAndFileManager.dll", "--show", "memories"]);
    }

    [Theory]
    [InlineData("/opt/astardev/AStarDev.PhotoAndFileManager", new[] { "/opt/astardev/AStarDev.PhotoAndFileManager" })]
    [InlineData("/usr/lib64/dotnet/dotnet", new[] { "/usr/lib64/dotnet/dotnet", "/opt/astardev/AStarDev.PhotoAndFileManager.dll" })]
    public void run_itself_as_the_app_host_or_as_dotnet_with_the_assembly(string processPath, string[] command)
        => MemoriesLaunch.SelfCommand(processPath, "/opt/astardev/AStarDev.PhotoAndFileManager.dll").ShouldBe(command);

    [Theory]
    [InlineData(new[] { "--show", "memories" }, true)]
    [InlineData(new[] { "--verbose", "--show", "memories" }, true)]
    [InlineData(new[] { "--show" }, false)]
    [InlineData(new[] { "--show", "photos" }, false)]
    [InlineData(new string[0], false)]
    public void know_when_it_was_asked_to_show_the_memories(string[] args, bool shows) => MemoriesLaunch.ShowsMemories(args).ShouldBe(shows);
}
