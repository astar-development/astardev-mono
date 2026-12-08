namespace AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;

/// <summary>The system clock in the UTC zone, so time texts never depend on the machine's zone.</summary>
internal sealed class UtcZoneTime : TimeProvider
{
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
