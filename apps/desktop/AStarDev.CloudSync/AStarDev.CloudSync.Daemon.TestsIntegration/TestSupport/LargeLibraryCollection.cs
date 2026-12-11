namespace AStarDev.CloudSync.Daemon.TestsIntegration;

/// <summary>Runs the tests that copy a large library one at a time, so no more than one 600 MB copy exists at once.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LargeLibraryCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "Large libraries";
}
