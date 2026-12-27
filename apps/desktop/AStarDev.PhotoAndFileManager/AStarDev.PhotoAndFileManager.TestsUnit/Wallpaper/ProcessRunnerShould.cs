using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Wallpaper;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Wallpaper;

public sealed class ProcessRunnerShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task pass_each_argument_whole_without_a_shell()
        => (await new ProcessRunner().RunAsync("test", ["a b; echo c", "=", "a b; echo c"], Token)).ShouldBeOfType<Ok<Unit, string>>();

    [Fact]
    public async Task fail_with_the_exit_code_when_the_program_fails()
        => (await new ProcessRunner().RunAsync("test", ["a", "=", "b"], Token)).ShouldBeOfType<Fail<Unit, string>>().Error.ShouldContain("exited with code 1");

    [Fact]
    public async Task fail_when_the_program_cannot_start()
        => (await new ProcessRunner().RunAsync("no-such-program-for-the-photo-manager", [], Token)).ShouldBeOfType<Fail<Unit, string>>();
}
