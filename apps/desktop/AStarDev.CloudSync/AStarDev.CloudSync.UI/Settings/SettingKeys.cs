namespace AStarDev.CloudSync.UI.Settings;

/// <summary>The setting names the daemon accepts in <c>SetSetting</c>. The UI may not reference Ports, so the names are repeated here from <c>SettingNames</c>.</summary>
internal static class SettingKeys
{
    /// <summary>The UI theme name.</summary>
    public const string Theme = "theme";

    /// <summary>The UI language, a tag such as <c>en-GB</c>.</summary>
    public const string Language = "language";

    /// <summary>Whether a new conflict notifies, as <c>true</c> or <c>false</c>.</summary>
    public const string NotifyOnConflict = "notifications.conflicts";

    /// <summary>Whether a failed operation notifies, as <c>true</c> or <c>false</c>.</summary>
    public const string NotifyOnError = "notifications.errors";

    /// <summary>Whether a finished sync notifies, as <c>true</c> or <c>false</c>.</summary>
    public const string NotifyOnCompletion = "notifications.completion";

    /// <summary>Accounts whose finished folders do not notify, as account ids separated by commas; empty when every account notifies.</summary>
    public const string FolderScannedMutedAccounts = "notifications.folder-scanned-muted-accounts";

    /// <summary>Days audit entries are kept, a whole number from 1.</summary>
    public const string AuditRetentionDays = "retention.audit-days";

    /// <summary>Days telemetry is kept, a whole number from 1.</summary>
    public const string TelemetryRetentionDays = "retention.telemetry-days";

    /// <summary>How many operations may run on top of the one every account with work always gets, one of <c>SetSetting.ExtraParallelOperationsAllowedValues</c>.</summary>
    public const string ExtraParallelOperations = "scheduler.extra-operations";

    /// <summary>Whether the Search screen shows thumbnails: <c>true</c> or <c>false</c>.</summary>
    public const string SearchThumbnails = "search.thumbnails";

    /// <summary>The size of the Search screen's thumbnail tiles in pixels, one of the sizes <c>ThumbnailSizeViewModel</c> offers.</summary>
    public const string SearchThumbnailSize = "search.thumbnail-size";

    /// <summary>The size of the Duplicates screen's thumbnail tiles in pixels, one of the sizes <c>ThumbnailSizeViewModel</c> offers.</summary>
    public const string DuplicatesThumbnailSize = "duplicates.thumbnail-size";
}
