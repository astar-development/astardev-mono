namespace AStarDev.CloudSync.Ports;

/// <summary>The names of the settings the daemon keeps. <see cref="ISettingsStore"/> accepts only these.</summary>
public static class SettingNames
{
    /// <summary>The UI theme: <c>Dark</c>, <c>Light</c> or <c>System</c>. Defaults to <c>Dark</c>.</summary>
    public const string Theme = "theme";

    /// <summary>The UI language, a tag such as <c>en-GB</c> or <c>es-ES</c>. Defaults to <c>en-GB</c>. The UI falls back to <c>en-GB</c> for a language it has no texts for.</summary>
    public const string Language = "language";

    /// <summary>Whether a new conflict raises a notification: <c>true</c> or <c>false</c>. Defaults to <c>true</c>.</summary>
    public const string NotifyOnConflict = "notifications.conflicts";

    /// <summary>Whether a failed operation raises a notification: <c>true</c> or <c>false</c>. Defaults to <c>true</c>.</summary>
    public const string NotifyOnError = "notifications.errors";

    /// <summary>Whether a finished sync raises a notification: <c>true</c> or <c>false</c>. Defaults to <c>false</c>.</summary>
    public const string NotifyOnCompletion = "notifications.completion";

    /// <summary>The accounts whose "folder scanned" notifications are turned off, as account ids separated by commas. Defaults to empty, so every account notifies.</summary>
    public const string FolderScannedMutedAccounts = "notifications.folder-scanned-muted-accounts";

    /// <summary>How many days audit entries are kept, a whole number from 1. Defaults to <c>90</c>.</summary>
    public const string AuditRetentionDays = "retention.audit-days";

    /// <summary>How many days telemetry is kept, a whole number from 1. Defaults to <c>7</c>.</summary>
    public const string TelemetryRetentionDays = "retention.telemetry-days";

    /// <summary>How many days completed operations are kept for the history, a whole number from 1. Defaults to <c>30</c>. Failed and dead-lettered operations are kept until dealt with.</summary>
    public const string OperationRetentionDays = "retention.operation-days";

    /// <summary>
    /// How many operations may run on top of the one every account with work always gets, shared out in turn to accounts whose own limit allows more. One of <see cref="ExtraParallelOperationsAllowedValues"/>. Defaults to <c>4</c>.
    /// <c>0</c> runs strictly one operation per account, so account limits above one have no effect. A change applies without a restart.
    /// </summary>
    public const string ExtraParallelOperations = "scheduler.extra-operations";

    /// <summary>Whether the Search screen shows thumbnails: <c>true</c> or <c>false</c>.</summary>
    public const string SearchThumbnails = "search.thumbnails";

    /// <summary>The width and height of the Search screen's thumbnail tiles in pixels: a whole number from 48 to 256 in steps of 16. Defaults to <c>64</c>.</summary>
    public const string SearchThumbnailSize = "search.thumbnail-size";

    /// <summary>The width and height of the Duplicates screen's thumbnail tiles in pixels: a whole number from 48 to 256 in steps of 16. Defaults to <c>64</c>.</summary>
    public const string DuplicatesThumbnailSize = "duplicates.thumbnail-size";

    /// <summary>The values <see cref="ExtraParallelOperations"/> accepts, smallest first.</summary>
    public static IReadOnlyList<int> ExtraParallelOperationsAllowedValues { get; } = [0, 1, 2, 4, 6, 8];
}
