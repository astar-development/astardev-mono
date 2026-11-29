namespace AStarDev.SingleInstance;

/// <summary>This process is the running instance and holds the lock until <see cref="Instance"/> is disposed.</summary>
public sealed record Primary
{
    internal Primary(PrimaryInstance instance) => Instance = instance;

    /// <summary>The held lock and hand-off listener.</summary>
    public PrimaryInstance Instance { get; }
}

/// <summary>Another instance is running and agreed to show its window; this process should exit.</summary>
public sealed record HandedOff
{
    internal HandedOff()
    {
    }
}

/// <summary>Another instance holds the lock but did not answer in time; this process should still exit.</summary>
public sealed record NotAnswered
{
    internal NotAnswered()
    {
    }
}

/// <summary>The lock could not be created at all (for example the data folder cannot be written), so single instance cannot be enforced; the app should fail to start.</summary>
public sealed record LockUnavailable
{
    internal LockUnavailable()
    {
    }
}

/// <summary>What happened when the app tried to become the running instance. Match it exhaustively: only <see cref="Primary"/> means the app should keep starting.</summary>
public union InstanceClaim(Primary, HandedOff, NotAnswered, LockUnavailable);
