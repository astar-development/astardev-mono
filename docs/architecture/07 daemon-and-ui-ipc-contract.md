# 7 Daemon and UI IPC Contract

## Architectural Principles

### The Daemon Is The System Of Record

The daemon owns:

- Synchronisation state
- Reconciliation
- Operation planning
- Operation execution
- Provider communication
- Database access

The UI owns:

- Presentation
- User interaction
- Preferences
- Notifications

The UI must never access persistence directly.

---

### IPC Is The Only Integration Point

All communication between the UI and daemon occurs through the IPC contract.

Forbidden:

```text
UI -> SQLite
UI -> EF Core
UI -> Provider APIs
```

Allowed:

```text
UI
 ↓
IPC
 ↓
Daemon
```

---

### Command Query Event Separation

IPC messages are grouped into:

```text
Commands
Queries
Events
```

Each has a single responsibility.

---

## Transport

### Linux

Preferred:

```text
Unix Domain Socket
```

---

### Windows

Preferred:

```text
Named Pipe
```

---

### Abstraction

The transport implementation is hidden behind:

```csharp
IIpcServer
IIpcClient
```

Business logic must not depend on a specific transport.

---

## Commands

Commands request state changes.

Commands do not return current state.

### Examples

```csharp
ConnectAccount
DisconnectAccount
CreateSyncJob
DeleteSyncJob
AddSyncScope
SetSyncScopeSelection
RemoveSyncScope
StartSync
StopSync
PauseSync
ResumeSync
ResolveConflict
RetryOperation
SetSetting
StartReclassify
ImportClassification
AssignTerm, PromoteSuggestion, IgnoreSuggestion
CreateCategory, RenameCategory, DeleteCategory
CreateTerm, UpdateTerm, DeleteTerm
TagFilesByPath, UntagFilesByPath
```

---

### Example Command

```csharp
public sealed record StartSyncCommand(
    SyncJobId JobId);
```

Response:

```text
Accepted
Rejected
ValidationError
```

---

## Queries

Queries obtain state.

Queries do not mutate state.

### Examples

```csharp
GetAccounts
GetSyncJobs
GetSettings
GetSyncScopes
GetConflicts
GetOperations
GetStatistics
GetDaemonStatus
```

---

### Example Query

```csharp
public sealed record GetSyncJobQuery(
    SyncJobId JobId);
```

Result:

```csharp
public sealed record SyncJobView(...);
```

---

## Events

Events are emitted by the daemon.

The UI subscribes.

Events represent facts.

---

### Examples

```csharp
SyncStarted
SyncPaused
SyncCompleted
ConflictDetected
OperationQueued
OperationCompleted
OperationFailed
AccountConnected
AccountDisconnected
```

---

## Implemented Messages

The examples above show the shape. This is what the daemon serves today (`AStarDev.CloudSync.IPC`). A request the daemon cannot answer gets the failure reply described under Failure Handling.

### Commands

Answered with a `CommandResult` (`Accepted`, `Rejected` or `ValidationError`, an optional message for the user and, when the daemon had one, the `TraceId` of the request).

```text
ConnectAccount, DisconnectAccount
CreateSyncJob, AddSyncScope, SetSyncScopeSelection, RemoveSyncScope
                       (SetSyncScopeSelection changes effective folder selection; an unchecked child of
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
RemoveDuplicateCopies  (moves the chosen copies of duplicate groups to the desktop trash; see GetDuplicateRemoval)
TagFilesByPath         (attaches tags, each a term text and a category name, to files named by absolute local path; see GetFileTagging)
UntagFilesByPath       (removes such tags from files named by absolute local path, keeping the terms; see GetFileTagging)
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
Classification:      ExportClassification, GetClassificationImportSummary, GetClassificationTerms, GetTermFiles, GetClassificationSuggestions, GetReclassifyStatus, GetFileTagging
Search:              SearchFiles, GetSearchCategories
Statistics:          GetFileStatistics, ListImageFiles
Duplicates:          GetDuplicateGroups, GetDuplicateCopies, GetDuplicateRemoval, GetDuplicateRemovalSupport
Telemetry:           GetLogs, GetTraces, GetMetrics, GetDiagnostics
```

- `GetSettings` returns every known setting with its saved value or its default; `SetSetting` refuses an unknown name or a value the setting does not allow.
- `GetClassificationTerms` returns every category and one page of the terms, ignored ones included, each with its file count.
  The daemon filters (text or category, ignoring case), orders (term, category or file count, either way) and pages (at most 500 per call) and says how many terms match in all, because the whole vocabulary is several megabytes and one IPC message may not exceed 1 MiB.
  `GetTermFiles` pages the files of one term in path order, 500 at most per call, each with the name of its account.
  `GetClassificationSuggestions` scans every file path for unreviewed words on each call, so it can take a while on a large index; it pages the words most common first, then alphabetically, as below.
- `SearchFiles` returns one page (at most 100) of the files of every account that match all the filters: every word of the name text in the file name, in any order (with `IncludeFolders`, anywhere in its path), size strictly greater and/or less than a number of bytes, and the chosen terms: a file
  must be linked to an active chosen term in each category the
  chosen terms belong to (any term within a category, every category).
  Name and term text ignore case and accents ("malaga" finds "Málaga"); term text matches whole words of a term ("red" finds "red car", not "Fred") unless `TermInsideWords` is set.
  Optional filters, which a client that does not send them leaves off: one account; a modified time at or after `ModifiedFrom` and before `ModifiedBefore` (the local time when the size is read from disk, otherwise the provider's); and `ImagesOnly`, the image extensions `GetFileStatistics` uses.
  Date taken is not known to the daemon; the photo manager filters by it from its own index.
  The daemon orders by name, size or category (the alphabetically first one, files without a category last in both directions) and says how many files match.
  Size is the size on disk when the file is there, otherwise at the provider; folders and files stored in neither place are left out.
  A result carries the absolute local path only when the file is on disk, which the UI reads to draw thumbnails, and the first term alphabetically, leaving out one that only repeats the extension.
  Persistence filters, orders and pages in SQL over a `FileSearch` table that database triggers keep current; it holds each file's path, account, modified time and lower-cased extension, so those filters read one table.
  Name text is matched by a .NET function the store registers on its connection, because SQLite folds neither accents nor non-ASCII case; the triggers never call it.
  Term filters read the chosen terms' links through the `FileLinks` term index and keep the files whose id is in that list, which is about 20 times faster on a million files than testing each file's links in name order.
  `FileSearchVolumeShould` measures a million files: no filter about 40 ms, name about 0.2 to 0.6 s, name with folders about 0.4 to 0.7 s, term text, chosen term, account, modified time or images only about 0.15 to 0.3 s, with page 5,000 close to page 1.
  `GetSearchCategories` lists, in name order, the categories that hold an active term linked to at least one file, each with those terms in text order and their file counts; the UI shows one dropdown of terms per category.
  A count includes only files `SearchFiles` can return, so filtering by a term finds as many files as its count says.
- `GetFileStatistics` counts the files of every account, or of one account, optionally only those whose extension marks them as images.
  It returns the file count and total size; how many files were first seen (`Items.CreatedUtc`) since midnight today, Monday this week and the first of this month in the daemon's local time; counts per size band, largest band first, every band listed;
  the largest files (0 to 100, 20 by default); counts per lower-cased extension, most files first, at most 50; and counts per category through active terms (a file in two categories counts in both) plus how many files have no category.
  Size, folders and files stored nowhere are treated as in `SearchFiles`.
  It also returns `NewFilesByDay`: how many files were first seen on each of the last 30 local days, oldest first, ending today; a client reads an empty list from a daemon that does not send it.
  Persistence streams the matching files once and counts them in .NET, because one read of a million rows is several times faster than one aggregate query per statistic; only the category counts are done in SQL.
  The photo manager's dashboard is its first client.
- `ListImageFiles` returns one page of the image files of every account, in item id order, so the photo manager can keep its own index without paging `SearchFiles` with deep offsets.
  A file is an image when its extension is in the list `GetFileStatistics` uses for `ImagesOnly`; both read the daemon's one `ImageExtensions` list.
  Pages are keyed by item id, never by offset: the client passes the last page's `NextAfterItemId` as `AfterItemId` until it is null, so every page costs the same however deep it is.
  A page holds at most 1,000 entries, and fewer when their estimated JSON size would not fit the 1 MiB frame.
  Each file carries its item id, account id and name, relative path, absolute path (null when not on disk), size (on disk, otherwise at the provider), local QuickXorHash (null when not on disk or not hashed), modified time, first-seen time (`Items.CreatedUtc`) and active term ids.
  It also carries `Categories`, the names of its active terms' categories, each once, and `Places`, the text of its active terms in the `Place` category.
  The photo manager uses them to leave categories such as documents out of memories and to name places. A client reads empty lists from a daemon that does not send them.
  Renaming a category stamps no change, so a client sees a renamed category on the files changed later or after a full listing.
  Changes are followed by an opaque change cursor, not by time, so no clock is involved.
  Database triggers bump the one-row `ChangeCounter` table inside the same write and stamp `Items.ChangeNumber` when an item is added, or its path, presence on disk or item type changes,
  when its `Local` or `Remote` snapshot is added, removed or changes size, hash or modified time, when a term link is added or removed, and when a linked term changes status.
  An `Items` delete trigger writes a `RemovedItems` tombstone with its own change number, so every delete path, cascades included, is covered.
  Every page carries `ChangeCursor`, the highest committed change number, read before the page; the client keeps the first page's value unchanged through the rest of the listing and sends it as `SinceChange` next time.
  SQLite has one writer, so a number taken by a write still open is above any committed value a reader saw; a change committed during a listing is therefore listed next time, never skipped, and a change seen twice is harmless.
  With `SinceChange`, only files whose `ChangeNumber` is above it are listed, and `RemovedItemIds` names the items removed after it, plus changed files now stored nowhere.
  Tombstones are kept for 30 days and pruned hourly; pruning raises `ChangeCounter.PruneFloor` to the highest change number it forgot, and a `SinceChange` below that floor, or above any number issued, answers an empty page with `FullResyncRequired`, and the client lists everything again.
  The triggers add about 15% to inserting 100,000 items with their snapshots (3.65 s to 4.27 s) and about 0.3 s to updating 100,000 snapshot hashes (0.10 s to 0.42 s).
  Files stored nowhere are left out of a full listing; like the other queries it is refused in recovery mode.
  The photo manager is its client: it keeps its own index in `$XDG_DATA_HOME/astardev-photomanager/photos.db` (SQLite, WAL), never CloudSync's database, and syncs it on start and every five minutes (`PhotoIndex:SyncInterval`).
  It commits each page with the listing's progress (the first page's `ChangeCursor` and the last `NextAfterItemId`), so a listing cut short carries on after a restart, and stores the cursor for the next `SinceChange` only once the listing completes.
  It deletes the rows named in `RemovedItemIds`; after `FullResyncRequired` it lists everything again and deletes every row that listing did not see; a file whose local hash changed is queued for metadata and perceptual hashing again.
  A full listing of 500,000 images takes about 7 to 8 s over 500 pages on a developer machine, measured by `ImageFilesVolumeShould` on a copy of a cached seeded database (`LargeLibraryDatabase`, cache folder from `ASTARDEV_TEST_DB_CACHE`, else the temp folder).
- `GetDuplicateGroups` returns one page (at most 20) of the groups of byte-identical files: two or more files on disk in the same account with equal size and equal local content hash.
  Empty files and files with no local hash yet are left out, and the reply says how many non-empty files on disk have no hash, so an empty list is not mistaken for a complete one.
  One absolute path reached through two sync jobs counts as one file.
  Groups are ordered by wasted space (size times the copies beyond the first), and the reply carries the total wasted space of every group.
  Each group carries its first copies (at most 5) in path order, each with its absolute local path for thumbnails, its categories and first term; `GetDuplicateCopies` pages the rest of one group (at most 100 per call) by account, size and hash, so no reply exceeds the 1 MiB frame.
  `GetDuplicateGroups` optionally filters by file name words (with `IncludeFolders`), minimum size, size strictly less than a number of bytes, term text (with `TermInsideWords`) and chosen terms, matched as in `SearchFiles`.
  The filters are combined with AND, and a group matches when any of its copies matches, then keeps every copy and its full wasted space.
  The totals in the reply cover the matching groups only.
  Persistence groups local snapshots in SQL through a partial `Size, Hash` index on `ItemSnapshots`, so pairs that occur once are dropped before any item is joined; no file is read or hashed.
  Both queries fail with `HandlerFailed` while the database is in recovery mode.
- `RemoveDuplicateCopies` names, per group (account, size, hash), the item ids of the copies to remove under a caller-chosen `RemovalId`.
  The daemon reads each group again and, just before acting, checks on disk that every chosen copy and at least one kept copy still have the group's size and hash; a group whose choice would remove every copy it holds, or that no longer matches, loses nothing.
  Each chosen file is moved to the desktop trash with `gio trash` (Linux only; the path is passed as one argument, never through a shell), which uses the trash of the drive that holds it.
  A file the trash refuses stays in place and is never deleted another way (`CS-DAEMON-0002`); one failure does not stop the other groups.
  Every removed file gets a `DuplicateCopyRemoved` audit entry.
  No provider is called: the local observer records the file gone and the planner queues `DeleteRemote`, or a `KeepDelete` conflict when the cloud copy changed meanwhile.
  The command is `Rejected` in recovery mode or when `GetDuplicateRemovalSupport` is not `Available` (not Linux, or `gio` missing), and `ValidationError` when a group names no copy.
  `GetDuplicateRemoval` returns the per-file outcome (`Removed`, `EveryCopyChosen`, `GroupChanged`, `TrashFailed`, `Failed`) of the latest removal only.
- `StartReclassify` answers at once and the run goes on in the background; it is `Rejected` while a run is active. `GetReclassifyStatus` says whether a run is active, how far it has got, and when the last one finished.
- The classification commands answer `ValidationError` when the text given is blank, `Rejected` with a message for the user when the daemon cannot do it (a name already taken, a category that still holds terms, a file or term that is gone), and `Accepted` once done.
  `AssignTerm`, `PromoteSuggestion`, `IgnoreSuggestion` and `CreateTerm` are safe to send twice.
  A term the user edits becomes a user term; an ignored term is kept, never deleted, so it never comes back as a suggestion.
  Every change drops the daemon's cached vocabulary, and the new vocabulary applies to files classified from then on; a reclassify applies it to the rest.
- `TagFilesByPath` lets another program on the machine, such as the wallpaper scraper, tag the files it saves into a synced folder.
  Under a caller-chosen `TaggingId` it names, per file, its absolute local path and its tags, each a term text and a category name.
  The whole command must fit the 1 MiB frame, so a large set of files is sent as several commands.
  The daemon finds each path under the local root of every sync job and keeps it when the job's scopes cover it (document 25's `ScopeCoverage`), then looks the file up by its path below the root.
  It finds each category by name ignoring case, creating it when none has the name, and each term by normalised text in that category, creating it as an active term with source `External` when none has the text.
  An existing term is never changed: its text, source and status stay as the user left them.
  A tag whose term the user ignored is not attached and the term stays ignored.
  Links are written as user links, so no reclassify removes them, and sending the same command twice is safe.
  The command is `Rejected` in recovery mode or when a store fails (nothing is held back, so it can be sent again), and `ValidationError` when it names no file.
  `GetFileTagging` returns, for the latest tagging only and in the order sent, each path with `Tagged` (tags attached, ignored terms skipped), `NotYetKnown` (inside a scope, but the daemon has not recorded the file yet; send it again later) or `OutsideScope` (outside every scope, or not an absolute
  path; it can never be tagged).
- `UntagFilesByPath` undoes `TagFilesByPath`, for example when a photo's location changed or an automatic tag was wrong, with the same shape and the same path rules.
  Each tag's category and term are found as `TagFilesByPath` finds them, whatever the term's status, but nothing is created: a tag with no stored term is skipped.
  Only the link between each file and the term is removed, whether the user or classification made it; the term stays, so other files keep it.
  Each removed link is recorded in the audit trail as `FileTagRemoved`, with the item as aggregate and the term's id, text and category as details.
  Sending the same command twice is safe: the second finds nothing to remove and records nothing.
  It is `Rejected` and `ValidationError` like `TagFilesByPath`, and `GetFileTagging` reads its result, with `Untagged` in place of `Tagged`.
- `ExportClassification` and `ImportClassification` move the classification file (document 25) in parts of at most 512 KiB, so it fits the 1 MiB frame.
  Export part zero builds the file and the later parts, under the same `ExportId`, are cut from it.
  Import parts are sent in order under one `ImportId`, up to 64 MiB in all, and nothing is written until the last arrives.
  The daemon holds one export and one upload at a time.
  `GetClassificationImportSummary` then says how many categories the latest import added and how many terms it added or updated.
- `GetHistory` lists the operations that completed or were dead-lettered, most recently finished first, at most 500, so the limit keeps the 500 most recently finished.
  `HistoryEntryView.Timestamp` is when the operation finished, and the `From` and `To` filters apply to it.
  An operation with no recorded finish time (stored before the time was recorded) uses the time it was queued for all three.
  `ExportHistory` writes every matching operation in the same order.
- `ExportHistory` and `ExportAudit` take the same filter as `GetHistory` and `GetAudit` and return `ExportView(Csv)`: RFC 4180 with a header row, and a leading `'` on any cell that starts with `=`, `+`, `-` or `@`.
- `GetAudit` first prunes entries older than the `retention.audit-days` setting (default 90), then returns one page of the entries in the range, newest first. `ExportAudit` writes every entry, also newest first.
- `GetAudit`, `GetConflicts`, `GetDeadLetters`, `GetRemoteFolders` and `GetClassificationSuggestions` page the same way, so one answer fits the 1 MiB frame: each query takes `Skip` (a negative value counts as zero) and `Take` (default 200, brought into 1 to 500), and each view carries `Total`, the
  number of items in all.
  The UI asks for `Skip` equal to the items shown and offers "Load more" while fewer than `Total` are shown.
  Audit, conflicts and dead letters are paged in SQL.
  The provider cannot page by name, so `GetRemoteFolders` reads every child, sorts the subfolders by name and cuts the page in the daemon.
  Suggestions come from a scan of every path, so `GetClassificationSuggestions` ranks the whole list and cuts the page in the daemon too; a promote or ignore removes the word from the rows shown, which keeps the next `Skip` in step without a new scan.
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
ReclassifyProgressChanged (after each batch of files, and once more when the run ends)
```

A crawl progress report sends `CrawlProgressChanged` and `ActivityChanged` before the crawl continues. It asks the queue poll to run at once for `SyncStatusChanged`, `DashboardChanged` and `QueueChanged`, without waiting for it; requests still unanswered count as one.

A client reads the current state with a query when a screen opens, then follows the events.

---

## Event Streaming

The UI establishes a long-lived subscription.

```text
UI Connected
      ↓
Subscribe
      ↓
Receive Events
      ↓
Update View Models
```

Polling should be avoided where possible.

---

## Projection Models

IPC messages must not expose domain models directly.

Domain:

```csharp
SyncItem
Conflict
Operation
```

Remain internal.

The UI receives projection models.

Example:

```csharp
SyncJobView
ConflictView
OperationView
```

---

## Progress Reporting

Progress is delivered via events.

Example:

```csharp
public sealed record CrawlProgressChanged(
    SyncJobId JobId,
    long IndexedItems,
    long TotalItems);
```

---

## Conflict Workflow

### Daemon

```text
Conflict Detected
      ↓
Persist Conflict
      ↓
Journal Conflict
      ↓
Publish ConflictDetected
```

### UI

```text
Connect
      ↓
GetConflicts(SyncJobId) first page per job
      ↓
Follow ConflictDetected / ConflictResolved
      ↓
Collect User Decision
      ↓
Send ResolveConflict Command
```

---

### Conflict Contract

Query:

```csharp
public sealed record GetConflicts(Guid SyncJobId, int Skip = 0, int Take = 200) : IQuery<ConflictsView>;

public sealed record ConflictsView(int Total, IReadOnlyList<ConflictView> Conflicts);
```

`ConflictsView` holds one page of the job's open and deferred conflicts, oldest first, and `Total`, how many the job has in all. An unknown job lists none, with a `Total` of zero.

The UI keeps a total per job.
A `ConflictDetected` conflict whose job still has pages to load raises that total but is not added to the list, so the next page starts in the right place.
The tray badge and the dashboard show the sum of the totals, not the number of conflicts loaded.
A conflict that cannot be read fails the query with `HandlerFailed` and a message fit for display.

Projection:

```csharp
public sealed record ConflictView(
    Guid ConflictId, Guid SyncJobId, Guid ItemId, string Type,
    DateTimeOffset DetectedUtc, string Status, string Path,
    ConflictSideView? Local, ConflictSideView? Remote);

public sealed record ConflictSideView(string Path, DateTimeOffset ModifiedUtc, long SizeBytes);
```

- `Status` is `Open` or `Deferred`. A deferred conflict is still waiting and can be resolved.
- `Path` is relative to the synchronised root: remote path, else local path, else last reconciled path.
- `Local` and `Remote` are `null` when that side has no file, for example after a delete.

Command:

```csharp
public sealed record ResolveConflict(IReadOnlyList<Guid> ConflictIds, ConflictChoice Choice) : ICommand;

public enum ConflictChoice { KeepLocal, KeepRemote, KeepBoth, Defer }
```

One id is a single resolve; several are a bulk resolve with one choice. The daemon queues the work and journals every decision.

Response:

```text
Accepted         every conflict handled
Rejected         at least one not handled; the others are still resolved
ValidationError  no id given
```

Events:

```csharp
public sealed record ConflictDetected(ConflictView Conflict) : IEvent;

public sealed record ConflictResolved(
    Guid ConflictId, Guid SyncJobId, Guid ItemId, string Resolution, DateTimeOffset ResolvedUtc) : IEvent;
```

- `ConflictDetected` is published once per new open conflict.
- `ConflictResolved` is published for each resolved conflict, which then leaves `GetConflicts`.
- `Defer` publishes no event. The conflict stays listed with status `Deferred`.
- Events reach only subscribed clients. A client that connects later learns of conflicts through `GetConflicts`.

---

## Connection Lifecycle

### Daemon Start

```text
Start IPC Server (GetDaemonStatus only, state Starting)
      ↓
Report Each StartupStep As DaemonStatusChanged
      ↓
Map Every Handler, Report Running
```

While the state is `Starting`, `DaemonStatusView.Step` names the startup step and `Detail` the account or sync job it works on. Every request other than `GetDaemonStatus` fails with `HandlerFailed`. See doc 14.

---

### UI Start

```text
Connect
      ↓
GetDaemonStatus (Starting: subscribe, show each step, wait for Running)
      ↓
Query Initial State
      ↓
Subscribe To Events
```

---

### UI Disconnect

```text
Disconnect
```

Synchronisation continues.

---

## Security Principles

All IPC endpoints are local-machine only.

The initial design assumes:

```text
Single User
Single Machine
```

No remote access is exposed.

---

## Failure Handling

If the daemon becomes unavailable:

```text
UI
 ↓
Show Disconnected State
 ↓
Retry Connection
```

The UI must degrade gracefully.

### Failure Reply

A request the daemon cannot answer gets an error reply with the request id, a `message` fit for display and a `code`.
The code reads `CS-IPC-NNNN` and names the `IpcError` case the daemon hit; its help link is `https://astardevelopment.co.uk/errors/<code>`.
The client surfaces the reply as `HandlerFailed` with the code in `Reported`; a code it cannot read is dropped and the failure still arrives.

---

## Architectural Summary

The daemon owns behaviour.

The UI owns presentation.

Commands change state.
Queries read state.
Events report state changes.

The IPC contract is the only boundary between the two processes.
