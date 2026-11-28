namespace AStarDev.CloudSync.OneDrive;

/// <summary>The <c>OneDrive</c> configuration section.</summary>
internal sealed class OneDriveSettings
{
    /// <summary>Name of the configuration section that binds to this type.</summary>
    public const string ConfigurationSection = "OneDrive";

    /// <summary>Client id of the app registration used for sign-in. Missing or blank makes connecting fail with a message, not the daemon fail to start.</summary>
    public string? ClientId { get; set; }

    /// <summary>How long a chunk upload or a download read may go with no bytes moved before it fails as a transient error and retries. Read once, when the provider is created; defaults to 60 seconds. Zero, a negative value or more than about 49.7 days makes the host fail to start.</summary>
    public TimeSpan StallTimeout { get; set; } = TimeSpan.FromSeconds(60);
}
