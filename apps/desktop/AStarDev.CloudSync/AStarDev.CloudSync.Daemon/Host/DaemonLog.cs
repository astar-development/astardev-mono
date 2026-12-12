using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.IPC;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon;

internal static partial class DaemonLog
{
    [LoggerMessage(EventId = 6002, Level = LogLevel.Warning, Message = "Adding a sync scope failed: {Message} ({ErrorCode})")]
    internal static partial void AddSyncScopeFailed(ILogger logger, string message, ErrorCode errorCode);

    [LoggerMessage(EventId = 6003, Level = LogLevel.Information, Message = "Disconnected account {AccountId}")]
    internal static partial void AccountDisconnected(ILogger logger, Guid accountId);

    [LoggerMessage(EventId = 6004, Level = LogLevel.Warning, Message = "Disconnecting an account failed: {Message} ({ErrorCode})")]
    internal static partial void DisconnectAccountFailed(ILogger logger, string message, ErrorCode errorCode);

    [LoggerMessage(EventId = 6005, Level = LogLevel.Warning, Message = "Starting the sync failed: {Message} ({ErrorCode})")]
    internal static partial void StartSyncFailed(ILogger logger, string message, ErrorCode errorCode);

    [LoggerMessage(EventId = 6006, Level = LogLevel.Warning, Message = "Publishing {Event} failed: {Error} ({ErrorCode})")]
    internal static partial void PublishFailed(ILogger logger, string @event, object error, ErrorCode errorCode);

    [LoggerMessage(EventId = 6007, Level = LogLevel.Information, Message = "Answering {Query} with daemon state {State}")]
    internal static partial void AnsweringDaemonStatus(ILogger logger, string query, DaemonState state);

    [LoggerMessage(EventId = 6008, Level = LogLevel.Warning, Message = "Saving a setting failed: {Message} ({ErrorCode})")]
    internal static partial void SetSettingFailed(ILogger logger, string message, ErrorCode errorCode);

    [LoggerMessage(EventId = 6009, Level = LogLevel.Information, Message = "Connected account {AccountId}")]
    internal static partial void AccountConnected(ILogger logger, Guid accountId);

    [LoggerMessage(EventId = 6010, Level = LogLevel.Warning, Message = "Connecting an account failed: {Message} ({ErrorCode})")]
    internal static partial void ConnectAccountFailed(ILogger logger, string message, ErrorCode errorCode);

    [LoggerMessage(EventId = 6011, Level = LogLevel.Information, Message = "Created sync job {Job} in {Mode} mode")]
    internal static partial void SyncJobCreated(ILogger logger, Guid job, BootstrapMode mode);

    [LoggerMessage(EventId = 6012, Level = LogLevel.Warning, Message = "Creating a sync job failed: {Message} ({ErrorCode})")]
    internal static partial void CreateSyncJobFailed(ILogger logger, string message, ErrorCode errorCode);

    [LoggerMessage(EventId = 6013, Level = LogLevel.Warning, Message = "Removing a sync scope failed: {Message} ({ErrorCode})")]
    internal static partial void RemoveSyncScopeFailed(ILogger logger, string message, ErrorCode errorCode);

    [LoggerMessage(EventId = 6014, Level = LogLevel.Information, Message = "A client asked the daemon to stop (restart requested: {Restart})")]
    internal static partial void StopRequested(ILogger logger, bool restart);

    [LoggerMessage(EventId = 6015, Level = LogLevel.Warning, Message = "Changing an account's concurrent operations failed: {Message} ({ErrorCode})")]
    internal static partial void SetAccountConcurrencyFailed(ILogger logger, string message, ErrorCode errorCode);

    [LoggerMessage(EventId = 6016, Level = LogLevel.Warning, Message = "Adding a local folder as a sync scope failed: {Message} ({ErrorCode})")]
    internal static partial void AddLocalFolderScopeFailed(ILogger logger, string message, ErrorCode errorCode);

    [LoggerMessage(EventId = 6017, Level = LogLevel.Warning, Message = "Pausing the sync failed: {Message} ({ErrorCode})")]
    internal static partial void PauseSyncFailed(ILogger logger, string message, ErrorCode errorCode);

    [LoggerMessage(EventId = 6018, Level = LogLevel.Information, Message = "All syncing is paused")]
    internal static partial void SyncPaused(ILogger logger);

    [LoggerMessage(EventId = 6019, Level = LogLevel.Warning, Message = "Resuming the sync failed: {Message} ({ErrorCode})")]
    internal static partial void ResumeSyncFailed(ILogger logger, string message, ErrorCode errorCode);

    [LoggerMessage(EventId = 6020, Level = LogLevel.Information, Message = "All syncing is resumed")]
    internal static partial void SyncResumed(ILogger logger);

    [LoggerMessage(EventId = 6030, Level = LogLevel.Warning, Message = "The drive information of the providers screen could not be read: {Message} ({ErrorCode})")]
    internal static partial void DriveInfoUnavailable(ILogger logger, string message, ErrorCode errorCode);

    [LoggerMessage(EventId = 6031, Level = LogLevel.Warning, Message = "A classification command was refused: {Message} ({ErrorCode})")]
    internal static partial void ClassificationCommandRefused(ILogger logger, string message, ErrorCode errorCode);

    [LoggerMessage(EventId = 6032, Level = LogLevel.Warning, Message = "Tagging files by path was refused: {Message} ({ErrorCode})")]
    internal static partial void TagFilesByPathRefused(ILogger logger, string message, ErrorCode errorCode);

    [LoggerMessage(EventId = 6033, Level = LogLevel.Information, Message = "Files tagged by path: {Tagged} tagged, {NotYetKnown} not yet known, {OutsideScope} outside every sync scope")]
    internal static partial void FilesTaggedByPath(ILogger logger, int tagged, int notYetKnown, int outsideScope);

    [LoggerMessage(EventId = 6034, Level = LogLevel.Information, Message = "Files untagged by path: {Removed} links removed, {Untagged} files untagged, {NotYetKnown} not yet known, {OutsideScope} outside every sync scope")]
    internal static partial void FilesUntaggedByPath(ILogger logger, int removed, int untagged, int notYetKnown, int outsideScope);

    [LoggerMessage(EventId = 6040, Level = LogLevel.Warning, Message = "A duplicate copy could not be moved to the trash and stays in place ({ErrorCode})")]
    internal static partial void DuplicateCopyNotTrashed(ILogger logger, ErrorCode errorCode);

    [LoggerMessage(EventId = 6041, Level = LogLevel.Information, Message = "A duplicate group was left untouched: {Outcome}")]
    internal static partial void DuplicateGroupUntouched(ILogger logger, DuplicateRemovalOutcome outcome);

    [LoggerMessage(EventId = 6042, Level = LogLevel.Information, Message = "A duplicate copy was moved to the trash")]
    internal static partial void DuplicateCopyTrashed(ILogger logger);
}
