namespace AStarDev.SingleInstance;

/// <summary>Creates <see cref="InstanceClaim"/> cases.</summary>
internal static class InstanceClaimFactory
{
    /// <summary>Creates the primary case.</summary>
    public static InstanceClaim CreatePrimary(PrimaryInstance instance) => new Primary(instance);

    /// <summary>Creates the handed-off case.</summary>
    public static InstanceClaim CreateHandedOff() => new HandedOff();

    /// <summary>Creates the not-answered case.</summary>
    public static InstanceClaim CreateNotAnswered() => new NotAnswered();

    /// <summary>Creates the lock-unavailable case.</summary>
    public static InstanceClaim CreateLockUnavailable() => new LockUnavailable();
}
