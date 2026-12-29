# 7 Daemon and UI IPC Contract

> **Behaviour lives in the spec.**
> The transport, message kinds, framing, failure replies, startup gate and reconnection are specified in [`cloudsync/daemon-ipc`](../behaviour/cloudsync/daemon-ipc.md).
> This document keeps the reasoning behind them, and a message catalogue for reference; conflict messages are specified in [`cloudsync/conflict-resolution`](../behaviour/cloudsync/conflict-resolution.md).
> Where they disagree, the spec wins.

---

## Why the Daemon Is the System of Record

The daemon owns sync state, reconciliation, planning, execution, provider access and the database.
UI clients own presentation, interaction, preferences and notifications.
Synchronisation keeps running whether or not a UI is open, so the state has to live in the process that is always running.
A UI that read the database or called the provider directly would race the daemon and could see, or write, state the daemon has not decided.

## Why IPC Is the Only Integration Point

```text
UI → IPC → Daemon
```

Forbidden: UI to SQLite, UI to EF Core, UI to provider APIs.
One boundary means one place to check, test and secure; the module rules in doc 11 enforce it.
The desktop UI and the localhost web UI (doc 26) are both clients of the same contract.

## Why Commands, Queries and Events Are Separate

Commands change state, queries read it, events report that it changed.
Keeping them apart means a query can be retried freely, a command's outcome is explicit (accepted, rejected or validation error), and a UI follows changes by subscribing instead of polling.

## Why Clients See Projections

IPC messages carry view models made for clients, never domain or persistence types.
The domain can then change without breaking every client, and nothing internal leaks across the process boundary.

## Why the Socket Is Local and Owner-Only

The design assumes one user on one machine, so nothing is exposed beyond it.
The socket and its directory are restricted to their owner, so another local user cannot send commands that would move or delete the owner's files.
Windows named pipes are not built; the target platform is Linux.

## Why Frames Are Size-Limited

A peer that sends, or a reply that would need, a huge frame could exhaust memory.
A fixed limit turns that into an ordinary failure reply, and the server keeps serving everyone else.

## Why There Is a Startup Gate

Startup reconnects accounts, recovers the queue and runs migrations before handlers are ready.
Answering only status queries until then lets a UI show each startup step instead of failing with confusing errors.

## Why the UI Must Survive the Daemon Going Away

The daemon can restart (an update, a crash, a stop from the user).
The UI shows a disconnected state and keeps retrying, so it recovers on its own, and closing a UI never stops synchronisation.

---

## Message Catalogue (reference, not normative)

This lists what the daemon serves today (`AStarDev.CloudSync.IPC`), as a map for readers.
It is not normative: each message's behaviour belongs to the spec of the feature it serves, and the code is the source of truth for message shapes.
A request the daemon cannot answer gets the failure reply specified in `cloudsync/daemon-ipc`.

### Commands

Answered with a `CommandResult` (`Accepted`, `Rejected` or `ValidationError`, an optional message for the user and, when the daemon had one, the `TraceId` of the request).

```text
ConnectAccount, DisconnectAccount
CreateSyncJob, AddSyncScope, SetSyncScopeSelection, RemoveSyncScope
                       (SetSyncScopeSelection changes effective folder or file selection; an unchecked child of
                       an included folder is stored as an exclusion)
AddLocalFolderScope   (one name from GetSyncScopes' UnsyncedFolders: the daemon creates the remote
                       folder of that name at the top of the job account's drive, reusing one already
                       there, then adds it as AddSyncScope does)
StartSync, StopSync
PauseSync              (pauses all sync jobs: no new operation, crawl or delta poll starts, running operations finish;
                       the pause survives a restart; while paused StartSync is Accepted but crawls nothing)
ResumeSync             (clears the pause: queued operations run and every enabled job crawls and polls again from its stored progress;
                       jobs held for another reason stay held; Accepted when nothing is paused)
StopDaemon
ResolveConflict, RetryOperation, IgnoreOperation
ResolveAllDeadLetters  (retries or ignores every dead-lettered operation in one transaction, only when there are exactly
                       ExpectedTotal of them; otherwise Rejected and nothing changes)
SetSetting
```

### Queries

```text
Accounts and sync:   GetAccounts, GetSyncJobs, GetSyncScopes, GetRemoteRootSummary, GetRemoteFolders, GetDriveInfo
                     (the last three carry the AccountId whose drive they read; a ConnectAccount answer carries the connected AccountId)
Status and activity: GetDaemonStatus, GetSyncStatus, GetDashboardSnapshot, GetActivities, GetQueue
Conflicts:           GetConflicts, GetDeadLetters
History and audit:   GetHistory, GetAudit, ExportHistory, ExportAudit
Providers:           GetProviders
Settings:            GetSettings
Files:               ListImageFiles
Old classifications: GetClassificationTerms, ListUserFileTags
Telemetry:           GetLogs, GetTraces, GetMetrics, GetDiagnostics
```

- `GetSettings` returns every known setting with its saved value or its default; `SetSetting` refuses an unknown name or a value the setting does not allow.
- `ListImageFiles` returns one page of the image files of every account, in item id order, so the photo and file manager can keep its own index. `IncludeVideos` and `IncludeOtherFiles` add the rest.
- `GetClassificationTerms` and `ListUserFileTags` only read what is left from when CloudSync classified files, for the photo and file manager's one-time copy.
  When there is nothing left, they fail with the message of a request the daemon does not know, which is how the copy learns it is not needed.
  A file is an image when its extension is in the daemon's `ImageExtensions` list.
  Pages are keyed by item id, never by offset: the client passes the last page's `NextAfterItemId` as `AfterItemId` until it is null, so every page costs the same however deep it is.
  A page holds at most 1,000 entries, and fewer when their estimated JSON size would not fit the 1 MiB frame.
  Each file carries its item id, account id and name, relative path, absolute path (null when not on disk), size (on disk, otherwise at the provider), local QuickXorHash (null when not on disk or not hashed), modified time and first-seen time (`Items.CreatedUtc`).
  Changes are followed by an opaque change cursor, not by time, so no clock is involved.
  Database triggers bump the one-row `ChangeCounter` table inside the same write and stamp `Items.ChangeNumber` when an item is added, or its path, presence on disk or item type changes,
  and when its `Local` or `Remote` snapshot is added, removed or changes size, hash or modified time.
  An `Items` delete trigger writes a `RemovedItems` tombstone with its own change number, so every delete path, cascades included, is covered.
  Every page carries `ChangeCursor`, the highest committed change number, read before the page; the client keeps the first page's value unchanged through the rest of the listing and sends it as `SinceChange` next time.
  SQLite has one writer, so a number taken by a write still open is above any committed value a reader saw; a change committed during a listing is therefore listed next time, never skipped, and a change seen twice is harmless.
  With `SinceChange`, only files whose `ChangeNumber` is above it are listed, and `RemovedItemIds` names the items removed after it, plus changed files now stored nowhere.
  Tombstones are kept for 30 days and pruned hourly; pruning raises `ChangeCounter.PruneFloor` to the highest change number it forgot, and a `SinceChange` below that floor, or above any number issued, answers an empty page with `FullResyncRequired`, and the client lists everything again.
  The triggers add about 15% to inserting 100,000 items with their snapshots (3.65 s to 4.27 s) and about 0.3 s to updating 100,000 snapshot hashes (0.10 s to 0.42 s).
  Files stored nowhere are left out of a full listing; like the other queries it is refused in recovery mode.
  The photo and file manager is its client: it keeps its own index in `$XDG_DATA_HOME/astardev-photomanager/photos.db` (SQLite, WAL), never CloudSync's database, and syncs it on start and every five minutes (`PhotoIndex:SyncInterval`).
  It commits each page with the listing's progress (the first page's `ChangeCursor` and the last `NextAfterItemId`), so a listing cut short carries on after a restart, and stores the cursor for the next `SinceChange` only once the listing completes.
  It deletes the rows named in `RemovedItemIds`; after `FullResyncRequired` it lists everything again and deletes every row that listing did not see; a file whose local hash changed is queued for metadata and perceptual hashing again.
  A full listing of 500,000 images takes about 7 to 8 s over 500 pages on a developer machine, measured by `ImageFilesVolumeShould` on a copy of a cached seeded database (`LargeLibraryDatabase`, cache folder from `ASTARDEV_TEST_DB_CACHE`, else the temp folder).
- `GetHistory` lists the operations that completed or were dead-lettered, most recently finished first, at most 500, so the limit keeps the 500 most recently finished.
  `HistoryEntryView.Timestamp` is when the operation finished, and the `From` and `To` filters apply to it.
  An operation with no recorded finish time (stored before the time was recorded) uses the time it was queued for all three.
  `ExportHistory` writes every matching operation in the same order.
- `ExportHistory` and `ExportAudit` take the same filter as `GetHistory` and `GetAudit` and return `ExportView(Csv)`: RFC 4180 with a header row, and a leading `'` on any cell that starts with `=`, `+`, `-` or `@`.
- `GetAudit` first prunes entries older than the `retention.audit-days` setting (default 90), then returns one page of the entries in the range, newest first. `ExportAudit` writes every entry, also newest first.
- `GetAudit`, `GetConflicts`, `GetDeadLetters` and `GetRemoteFolders` page the same way, so one answer fits the 1 MiB frame: each query takes `Skip` (a negative value counts as zero) and `Take` (default 200, brought into 1 to 500), and each view carries `Total`, the
  number of items in all.
  The UI asks for `Skip` equal to the items shown and offers "Load more" while fewer than `Total` are shown.
  Audit, conflicts and dead letters are paged in SQL.
  The provider cannot page by name, so `GetRemoteFolders` reads every child, sorts the subfolders by name and cuts the page in the daemon.
- `GetLogs`, `GetTraces` and `GetMetrics` read the separate `telemetry.db` (kept `retention.telemetry-days`, default 7).
  Logs and spans are stored with e-mail addresses and paths replaced; metric tags are not stored.
  `GetDiagnostics` returns only the name and status of each health check, never its description.
- `GetActivities` and `GetDashboardSnapshot` share one job-level rate and time-left, worked out in the daemon over a 60 second window; both are empty while the job waits to retry.
- `GetDeadLetters` gives each dead-lettered operation its item id and path (remote, else local, else last known; empty when the daemon does not know the item), `AccountName` (the display name of the account whose sync job queued the operation; empty when the daemon cannot find the job or account,
  and the card then hides the account while Retry and Ignore still work) and `LastError` as recorded.
  For a provider error that is the record text, `Permanent { Message = ..., Code = ..., HelpLink = ... }` (also `Transient`, `AuthenticationFailed` and `InvalidDeltaToken`).
  The UI shows that form as message, code and link, opens the link only when it is an `https` address, and shows any other text unchanged.
  The text is untrusted.
- `GetQueue` lists pending and running operations with a count per status; `Failed` includes dead-lettered operations.
  It also gives every connected account its running count against its own `MaxConcurrentOperations`, summed from a SQL group-by per job; the global `Running` count stays the total.
  `QueueChanged` carries the same per-account counts.
  The daemon reads only the rows it lists, filtered and limited in SQL, and takes the counts from a SQL group-by.
  Once an hour the daemon deletes completed operations created more than the `retention.operation-days` setting (default 30) ago, so `GetHistory` and the completed counts reach back that far; failed and dead-lettered operations are kept.

### Events

Published to every subscriber.

```text
AccountConnected, AccountDisconnected
ConflictDetected, ConflictResolved
CrawlProgressChanged (phase, items done and total; the finishing report also names account and folder)
ActivityChanged
DaemonStatusChanged
SyncStatusChanged   (published only when the status differs from the last one; the status says whether syncing is paused)
SyncPaused          (published once when PauseSync pauses syncing)
SyncResumed         (published once when ResumeSync resumes syncing)
DashboardChanged
QueueChanged        (the daemon polls the queue every 2 seconds and publishes on change)
```

A crawl progress report sends `CrawlProgressChanged` and `ActivityChanged` before the crawl continues. It asks the queue poll to run at once for `SyncStatusChanged`, `DashboardChanged` and `QueueChanged`, without waiting for it; requests still unanswered count as one.

A client reads the current state with a query when a screen opens, then follows the events.

---

## Conflict Workflow

How conflicts are listed (`GetConflicts`), resolved (`ResolveConflict` with `KeepLocal`, `KeepRemote`, `KeepBoth` or `Defer`) and announced (`ConflictDetected`, `ConflictResolved`) is specified in [`cloudsync/conflict-resolution`](../behaviour/cloudsync/conflict-resolution.md).
How a client keeps per-job totals and the tray badge while paging is specified in [`cloudsync/conflict-resolution`](../behaviour/cloudsync/conflict-resolution.md).
