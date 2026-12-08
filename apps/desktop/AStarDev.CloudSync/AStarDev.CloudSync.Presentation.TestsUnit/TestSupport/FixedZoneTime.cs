namespace AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;

/// <summary>A clock stopped at <paramref name="now"/> in a zone <paramref name="offset"/> from UTC, so time texts never depend on the machine's zone.</summary>
internal sealed class FixedZoneTime(DateTimeOffset now, TimeSpan offset) : TimeProvider
{
    public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone("Test", offset, "Test", "Test");

    public override DateTimeOffset GetUtcNow() => now;
}
