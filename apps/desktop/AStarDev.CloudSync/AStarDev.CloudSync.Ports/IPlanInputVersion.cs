namespace AStarDev.CloudSync.Ports;

/// <summary>Tells the planner whether anything it plans from may have changed, so a job is not planned again from the same state. Safe to read from any thread.</summary>
public interface IPlanInputVersion
{
    /// <summary>Starts at 0 and grows after every write this process commits that can change what planning a job produces, so an equal value means a new plan would read what the last one read. A write that cannot be told apart counts; storing a delta page without changes, which only moves
    /// bookmarks, does not. Writes by another process are not seen.</summary>
    long Version { get; }
}
