using Microsoft.Extensions.Options;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>Rejects a stall timeout that would fail every transfer at once or that a timer cannot wait for, so a bad setting stops the daemon at start instead of breaking each transfer.</summary>
internal sealed class OneDriveSettingsValidator : IValidateOptions<OneDriveSettings>
{
    private static readonly TimeSpan LongestTimerWait = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    /// <inheritdoc/>
    public ValidateOptionsResult Validate(string? name, OneDriveSettings options)
        => options.StallTimeout > TimeSpan.Zero && options.StallTimeout <= LongestTimerWait
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"{OneDriveSettings.ConfigurationSection}:{nameof(OneDriveSettings.StallTimeout)} must be greater than zero and at most {LongestTimerWait}, but was {options.StallTimeout}.");
}
