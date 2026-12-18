using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.SyncEngine.TestsUnit;

public sealed class BootstrapResolverShould
{
    [Theory]
    [InlineData(BootstrapMode.Download)]
    [InlineData(BootstrapMode.Upload)]
    public void leave_an_item_with_equal_fingerprints_on_both_sides_alone(BootstrapMode mode)
    {
        var state = ReconcilerStates.State(null, ReconcilerStates.Local("/A.txt", fingerprint: new ContentFingerprint("h")), ReconcilerStates.Remote("/A.txt", fingerprint: new ContentFingerprint("h")));

        Describe(BootstrapResolver.Resolve(mode, state)).ShouldBe("NoOp");
    }

    [Theory]
    [InlineData(BootstrapMode.Download, "UpdateLocal")]
    [InlineData(BootstrapMode.Upload, "UpdateRemote")]
    public void copy_the_authoritative_side_over_an_item_with_different_fingerprints(BootstrapMode mode, string expected)
    {
        var state = ReconcilerStates.State(null, ReconcilerStates.Local("/A.txt", fingerprint: new ContentFingerprint("h")), ReconcilerStates.Remote("/A.txt", fingerprint: new ContentFingerprint("g")));

        Describe(BootstrapResolver.Resolve(mode, state)).ShouldBe(expected);
    }

    [Theory]
    [InlineData(BootstrapMode.Download, "UpdateLocal")]
    [InlineData(BootstrapMode.Upload, "UpdateRemote")]
    public void copy_the_authoritative_side_when_the_remote_has_no_fingerprint(BootstrapMode mode, string expected)
    {
        var state = ReconcilerStates.State(null, ReconcilerStates.Local("/A.txt", fingerprint: new ContentFingerprint("h")), ReconcilerStates.Remote("/A.txt"));

        Describe(BootstrapResolver.Resolve(mode, state)).ShouldBe(expected);
    }

    private static string Describe(SyncDecision decision)
        => decision switch
        {
            Resolved resolved => string.Join("+", resolved.Steps),
            Conflicted conflicted => $"Conflict:{conflicted.Reason}"
        };
}
