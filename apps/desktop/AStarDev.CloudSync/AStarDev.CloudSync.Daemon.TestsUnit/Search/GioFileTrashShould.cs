using System.Runtime.Versioning;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Search;

// gio trash is the Linux trash; the class under test refuses on other platforms.
[SupportedOSPlatform("linux")]
public sealed class GioFileTrashShould : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("cloudsync-trash-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public async Task LeaveTheFileWhenTrashFails()
    {
        var file = Path.Combine(root, "a.txt");
        await File.WriteAllTextAsync(file, "keep", Token);

        var result = await new GioFileTrash("false").TrashAsync(file, Token);

        result.ShouldBeOfType<Fail<Unit, TrashFailed>>();
        (await File.ReadAllTextAsync(file, Token)).ShouldBe("keep");
    }

    [Fact]
    public async Task FailWhenTheToolSucceedsButTheFileStays()
    {
        var file = Path.Combine(root, "a.txt");
        await File.WriteAllTextAsync(file, "keep", Token);

        var result = await new GioFileTrash("true").TrashAsync(file, Token);

        result.ShouldBeOfType<Fail<Unit, TrashFailed>>();
        File.Exists(file).ShouldBeTrue();
    }

    [Fact]
    public async Task FailWhenTheToolIsMissing()
    {
        var file = Path.Combine(root, "a.txt");
        await File.WriteAllTextAsync(file, "keep", Token);
        var trash = new GioFileTrash($"cloudsync-no-such-tool-{Guid.NewGuid():N}");

        var result = await trash.TrashAsync(file, Token);

        trash.Support.ShouldBe(DuplicateRemovalSupport.TrashToolMissing);
        result.ShouldBeOfType<Fail<Unit, TrashFailed>>();
        File.Exists(file).ShouldBeTrue();
    }

    [Fact]
    public async Task PassThePathAsOneArgument()
    {
        var script = Path.Combine(root, "fake-gio");
        var log = Path.Combine(root, "args.txt");
        await File.WriteAllTextAsync(script, $"#!/bin/sh\nfor a in \"$@\"; do printf '%s\\n' \"$a\" >> '{log}'; done\nrm -- \"$3\"\n", Token);
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var file = Path.Combine(root, "-a b; rm x.txt");
        await File.WriteAllTextAsync(file, "gone", Token);

        var result = await new GioFileTrash(script).TrashAsync(file, Token);

        result.ShouldBeOfType<Ok<Unit, TrashFailed>>();
        (await File.ReadAllLinesAsync(log, Token)).ShouldBe(["trash", "--", file]);
        File.Exists(file).ShouldBeFalse();
    }
}
