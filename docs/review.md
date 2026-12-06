# CloudSync review

Date: 2026-11-28. Scope: `apps/desktop/AStarDev.CloudSync/` at `c823ad9`.

Four read-only reviews (Haiku subagents), collated here.
No code was changed.
File/line references come from the reviewers.
Spot-checked: `ItemStateStore.ListAsync` loads full snapshot history; 30 production files assign with `this.`; 6 `readonly object` locks.
Everything else is unverified, so treat "not found" as "not located".

## Summary

| Area | Headline | Suggested first action |
|---|---|---|
| Performance | `ItemSnapshots` and `Operations` grow without bound and are re-read in full every 2 s by `QueuePublisher`. | Write snapshots only on change, query latest-only in SQL, filter operations by status, add retention. |
| Docs vs built | Doc 11 dependency lists, Serilog mention, AppHost name and missing SingleInstance module are stale; doc 05 operation classes and doc 07 `GetSyncJobQuery`/`DeleteSyncJob` not built. | Decide doc-or-code per item (CLAUDE.md: ask before changing either). |
| Modern C# / house rules | `this.` in ~30 files, 6 `object` locks, ~31 internal nullable signatures, 12 `//` comments, 6 avoidable throws. | Mechanical sweep: primary ctors + `Lock`; then `Option<T>` migration. |
| Open issues | #364 (more providers), #365, #366, #367, #368, #369, #370 apply; #1416 and #1033 look closable; #1463 may not have shipped. | Verify #1463; close #1416/#1033; slice #364 per provider. |

## Performance

Paths relative to `apps/desktop/AStarDev.CloudSync/`. Ranked by expected impact.

| # | Location | Problem | Fix | Confidence |
|---|---|---|---|---|
| 1 | `Persistence/ItemStateStore.cs:17-23` | See the notes below the table. | SQL-side latest-per-(ItemId, Source) projection, or cached state updated on write. | high |
| 2 | `Persistence/ItemIndexStore.cs:126` | `ItemSnapshotEntity` added for every provider item on every crawl/delta page, changed or not. No retention for `ItemSnapshots`. Root cause of most read cost in 1, 3, 4. | Write only when size/mtime/etag/hash differ; prune superseded rows. | high |
| 3 | `Persistence/LocalObservationStore.cs:18-27` | `ListPresentAsync` pulls every Local snapshot for subtree, `GroupBy`/`MaxBy` in memory. Every local scan. | SQL `GROUP BY ItemId` with `MAX(ObservedUtc)`, or latest row/column. | high |
| 4 | `Persistence/LocalObservationStore.cs:47` | `RecordAsync` loads all Local snapshots of known items, tracked (no `AsNoTracking()`), to find max per item. | As 3. | high |
| 5 | `Persistence/OperationStore.cs:177-184` | `ListAsync` reads every operation row, maps in memory; called every 2 s (`QueueQuery`, `ProvidersQuery`, `HistoryQuery`). Completed rows never deleted. | SQL filter `Status in (Pending, Running)` + `Take`; retention prune for completed rows. | high |
| 6 | `Daemon/QueuePublisher.cs:27` | Queue, sync-status, dashboard, providers reads recompute from full tables each tick; change detection only after read. | Store-write version counter checked cheaply, or event-driven invalidation. | medium-high |
| 7 | `SyncEngine/SyncPlanner.cs:101-118,157,191` | See the notes below the table. | One context/transaction per plan batch; refresh conflict count once per plan. | medium-high |
| 8 | `Persistence/ItemIndexStore.cs:157-176` | See the notes below the table. | Collect doomed roots first; recursive CTE or batched frontier; skip snapshots for doomed items. | medium |
| 9 | `Persistence/CloudSyncDbContext.cs:162-175` | Missing indexes: `Items(SyncJobId, LocalPath)`, `ItemSnapshots(ItemId, SnapshotSource, ObservedUtc)`. Not checked against model snapshot. | Add indexes (migration). | medium-high |
| 10 | `Persistence/LocalObservationStore.cs:72` | `substr(LocalPath, 1, n)` in `FromSql`: non-sargable. | Range predicate (`LocalPath >= prefix AND < prefix_next`) or parent column. | medium |
| 11 | `Persistence/FileClassificationStore.cs:76` | Offset paging `Skip/Take` ordered by unindexed `LocalPath`. | Keyset paging on `(LocalPath, Id)`. | medium |
| 12 | `OneDrive/RootEnumerator.cs:50-51` | `children` call without `$top`; default 200/page, max 1000. ~5x requests on large folders, more 429 exposure. | Append `?$top=1000`. | medium |
| 13 | `OneDrive/ItemTransfer.cs:132` | `new byte[chunkSize]` (10 MiB) per upload, LOH. | `ArrayPool<byte>.Shared.Rent`. | medium |
| 14 | `IPC/Envelopes.cs:65,75` | Serialize to `JsonElement`, then again to bytes, every frame. | Serialize once. | medium |

Notes:

- Row 1: `ListAsync` loads every File item of a job plus all `ItemSnapshots` history, groups in memory.
  Called via `OperationLookup.ItemsAsync`, `QueueQuery.DescribeAsync`, `DashboardSnapshotQuery.RunningAsync` from `QueuePublisher` every 2 s (`QueuePollInterval`).
  O(items x snapshot history) per job per tick.
- Row 7: Per item `KnownSnapshotStore.StageAsync` own DbContext + `ExecuteDelete` + `SaveChanges`; per op `EnqueueAsync` new context; per conflict journal append + `RefreshOpenConflictsAsync`. ~3-4 SQLite commits per item.
- Row 8: Tree delete: one query per depth per deleted root, tracked loads, `ChangeTracker.Entries<ItemSnapshotEntity>()` scan per root, inside loop over changes. Quadratic-ish on many folder deletes.

Speculative (low confidence):
- `SyncEngine/LocalObserver.cs:115-130`: sequential hashing; bounded parallelism 2-4 may help on SSD, hurt on HDD.
- `PathResolver.cs:40,118`: `folders.Clear()` on mismatch and at 100k forces extra Graph parent fetches.
- `OneDrive/RootEnumerator.cs:93-98`: `ContinueAsync` recurses per page; stack grows on huge listings.
- `Persistence/ItemIndexStore.cs:96-103`: unbounded `remoteIds.Contains`, no chunking.
- `Persistence/KnownSnapshotStore.cs:86-91`: `OR` in `Items` predicate may defeat indexes.
- `DashboardSnapshotQuery` (~41): `journal.ListAsync` from `UnixEpoch` every tick; filter not verified.

Notes: no pruning/compaction story for `Items`/`ItemSnapshots`. No perf or benchmark tests for persistence, crawl or planner. Smallest high-value set: 1-5. Not checked: `OperationStore.EnqueueAsync` body, `ClassificationReclassifier` batch path, UI thread paths.

## Documented vs built

Scope: docs/architecture 00, 05, 07, 09, 11, 12, 14, 15, 19, 25 and docs/runbooks against csproj refs, architecture tests, Daemon composition and UI views. PRDs not audited. Code blocks in docs 01 and 05 may be illustrative.

### Documented but not built

| Severity | Doc | Finding |
|---|---|---|
| medium | `05 operation-execution-pipeline.md` ~L381-386 | Lists `UploadFileOperation`, `DownloadFileOperation`, Rename/DeleteRemote/LocalOperation, `IOneDriveExecutor`, `ILocalFileExecutor`. Code has one `Operation` record plus `OperationType` enum (`Domain/OperationType.cs:4`). |
| medium | `07 daemon-and-ui-ipc-contract.md` L112, L171 | `DeleteSyncJob`, `GetSyncJobQuery` have no code. `RemoveSyncScopeHandler` may cover DeleteSyncJob intent (unverified). |
| low | `14 solution-startup-and-composition.md` L197-207 | Names `QueueSchedulerService`, `ProviderHealthService`, `RecoveryService` ("typical"). Code: `OperationScheduler`, `Daemon/ProviderHealthCheck.cs:9`. |

### Built but not documented

| Severity | Finding |
|---|---|
| medium | `AStarDev.SingleInstance` module (Daemon + UI ref it, own arch test) missing from doc 11 module list and doc 00 index; only doc 14 Stage 1 and observability runbook mention it. |
| low | UI refs Errors, Observability, SingleInstance; doc 11 gives no UI dependency list. |
| low | Ports store interfaces (`IAccountStore`, `ISyncJobStore`, `IOperationStore`, `IConflictStore`, ...) not named in any doc. |

### Contradictions (doc 15 + architecture tests agree with code; doc 11 is stale)

| Severity | Module | Doc 11 says | Code |
|---|---|---|---|
| medium | Ports | Domain, FunctionalParadigm | also Errors (doc 15 L238, `PortsArchitectureTestsShouldEnsure.cs:57` agree) |
| medium | SyncEngine | Domain, Ports | also Errors, Observability |
| medium | OneDrive | Domain, Ports | also Errors, Observability |
| low | IPC | Domain | also Errors; test `ipc_depends_on_domain_only` name overstates what it checks |
| low | Persistence | Domain, Ports | also Errors |
| low | Daemon | includes Ports | no direct Ports ref; omits Errors, Classification, SingleInstance |

Other contradictions:
- medium: doc 00 index §19 says "Eight destinations"; doc 19 (authoritative) lists nine incl. Classifications (`UI/Views/Screens/ClassificationsView.axaml`).
- medium: doc 11 Observability names Serilog (~L442). No Serilog anywhere; logging is OpenTelemetry + `ILoggerProvider` (`Daemon/DaemonServiceCollectionExtensions.cs:37`).
- low: doc 07 `StartSyncCommand` (L133); code `StartSync` (`IPC/StartSync.cs:14`).

### Stale names

- medium: doc 11 `AStarDev.CloudSync.AppHost`; actual `apps/Aspire/AStarDev.AppHost/AppHost.cs`.
- low: doc 01 L54 and doc 07 L299 `SyncItem`; no such type (possibly illustrative).

Not checked: PRDs, docs 08, 13, 20-24 behaviour, doc 00 invariants.

## Modern C# and house rules

About 1090 .cs files (obj/bin/Migrations excluded). Grep-based; paths relative to `apps/desktop/AStarDev.CloudSync/` with the `AStarDev.CloudSync.` prefix dropped. Not verified: XML-doc build check, multi-line `CancellationToken` signatures, full switch-statement list.

### Counts

| Category | Production | Test | Severity |
|---|---|---|---|
| `this.x = x` in constructors (CLAUDE.md: no `this.`) | ~114 lines in 30 files | 4 | medium |
| Capture-only ctor, not primary ctor | ~30 files | - | low |
| `object` lock, not `System.Threading.Lock` | 6 | - | medium |
| Nulls in private/internal code (should be `Option<T>`) | 31 signatures + ~40 literal sites | - | medium |
| `//` comments | 12 lines | - | medium |
| `throw` where `Result` fits | 6 sites | - | medium |
| Braces around single-statement body | 19 | 13 | low |
| String concat where interpolation fits | 8 lines | - | low |
| `== null` / `!= null` | 2 | 1 | low |
| `params T[]` | 2 | ~8 | low |
| Public non-sealed class | 1 | - | low |
| `Program.cs` access modifier / `using` order | 2 | - | low |
| `.Result` / `.Wait()` / `GetAwaiter().GetResult()` | 0 | 1 | - |
| `try/catch`, direct `logger.LogX`, block namespaces, old collection init | 0 | - | - |

### Details

**`this.` and primary constructors.** Pure-capture examples: `SyncEngine/ConflictResolver.cs:34-45` (12 deps), `SyncEngine/SyncPlanner.cs:40-49`, `SyncEngine/SyncRunner.cs:28-34` (`options.Value` needs a field), `SyncEngine/LocalObservationRunner.cs:19-21`,
`SyncEngine/CanonicalStateReader.cs:15-16`, `UI/ViewModels/Onboarding/OnboardingViewModel.cs:45-53`, `UI/ViewModels/StatusBarViewModel.cs:17-19`.
Most UI view models (Providers, Dashboard, Conflicts, Audit, Traces, Queue, Logs, Metrics, History, Diagnostics, Classification*), plus `TrayConflictBadge`, `DaemonNotificationBridge`, `MsalApplication`.
Keep the ctor body (drop only `this.`) in `SingleInstance/PrimaryInstance.cs:25-28`, which starts a listener.

**`object` locks.** `Daemon/TransferRate.cs:8`, `Daemon/SyncStatusQuery.cs:12`, `Daemon/QueueQuery.cs:11`, `Daemon/DashboardSnapshotQuery.cs:19`, `SyncEngine/LocalObserver.cs:154`, `SyncEngine/OperationScheduler.cs:14`.
Already `Lock`: `Daemon/ReclassifyTracker.cs:19`, `Daemon/TelemetryMetricSampler.cs:71`, `Classification/ClassificationVocabularyProvider.cs:12`.

**Nulls inside the app.** Examples: `SyncEngine/OperationPlanner.cs:48,50,58,63` (`return null`), `OneDrive/PathResolver.cs:49,88,106,144,150,154`, `Classification/ClassificationSuggestions.cs:53,60`, `Daemon/ConflictViewFactory.cs:49,52`, `Persistence/ItemStateStore.cs:34-43`,
`SyncEngine/UnixLocalIdentityReader.cs:16,27,30`, `SyncEngine/ItemPlan.cs:10`, `UI/ViewModels/Screens/SettingsViewModel.cs:266,294,374,393`, `SyncEngine/DeltaProcessingService.cs:95`.
Nullable value types (`long?`, `TimeSpan?`) are a grey area.
Public-boundary nulls (`UI/ViewLocator.cs:23`, pickers, `ConflictViewFactory.cs:29`) are allowed.

**`//` comments.** `Daemon/Program.cs:5`, `Daemon/DaemonServiceCollectionExtensions.cs:34`, `UI/Program.cs:8,9,10,15`, `Daemon/Startup/StartupHostedService.cs:15`, `IPC/FrameCodec.cs:33,67`.
`shortcut:` comments at `Daemon/IpcOptions.cs:9` and `IPC/IIpcClient.cs:22,37` follow the ponytail convention but break the CLAUDE.md rule, so they need a decision.

**Throws.** `SyncEngine/PhysicalLocalFileStore.cs:49` (`UnauthorizedAccessException`, should return `Result`/`Option`), `UI/Notifications/NotifySendNotifier.cs:53` (`Process.Start(...) ?? throw`), `Classification/EmbeddedWordLists.cs:29`, `Classification/EmbeddedClassificationSeedSource.cs:25,36`
(missing resources), `UI/UiServiceCollectionExtensions.cs:97`.
Allowed: `IHostedService` boundaries, `IPC/Envelopes.cs:70,80` inside `Try.Run`.

**Braces.** `UI/ViewLocator.cs:29`, `Persistence/CloudSyncDbContext.cs:212`, `SyncEngine/LocalObserver.cs:106,140,145`, `SyncEngine/DeltaProcessingService.cs:86`, `SyncEngine/InitialCrawler.cs:40`, `UI/ViewModels/ConnectionViewModel.cs:105,170`, `UI/ViewModels/ScopeSelectionViewModel.cs:318`,
`IPC/FrameCodec.cs:29`, `IPC/UnixSocketIpcClient.cs:37,109`, `IPC/UnixSocketIpcServer.cs:97,125,134,189`, `OneDrive/SecretToolTokenCacheStore.cs:98`, `Daemon/Startup/StateRecoveryStage.cs:42`.
Tests: mostly `TestsArchitecture/*ShouldEnsure.cs`.

**Small items.**
- String concat: `UI/ViewLocator.cs:33`, `Daemon/CsvRows.cs:17`, `SingleInstance/SingleInstanceGuard.cs:28,29`, `SingleInstance/HandOffProtocol.cs:42`, `Persistence/LocalObservationStore.cs:70`, `Classification/EmbeddedWordLists.cs:11,12`.
  Keep the SQL builders (`FileClassificationStore.cs:120,123`, `TermStore.cs:83`, `BulkSql.cs:10`).
- Null compare: `UI/ViewLocator.cs:28`, `Persistence/KnownSnapshotStore.cs:90`.
- `params`: `FakeProvider/FakeCloudProvider.cs:78,88` could be `params ReadOnlySpan<T>`.
- `UI/ViewLocator.cs:16` `public class ViewLocator` could be sealed (check Avalonia needs).
- `UI/Program.cs`: `using Avalonia;` before `using System;`; `sealed class Program` lacks `internal`.
- `IPC/EnvelopeChannel.cs:37` missing `ConfigureAwait(false)`, unlike its siblings.
- `Persistence/AccountEntity.cs:12-18` uses `required` on only some properties, unlike the other entities.
- `Observability/CorrelationScope.cs:25` XML doc example shows `logger.LogInformation(...)`, contradicting the logging rule.

## Open feature/enhancement issues vs CloudSync

Issue numbers #364-#370 are in this repo (astar-development/astardev-mono), copied on 2026-11-28; every other number refers to astar-development/astar-dev-mono.

Labels: `enhancement` is the only feature-type label (open: #1416, #1415, #1033). Most feature work is labelled `cloudsync` with `feat(cloudsync)` titles, so those are included. 24 open issues total.

| Issue # | Title | Labels | Status | How it applies to CloudSync (modification needed) | Effort |
|---|---|---|---|---|---|
| 1416 | CloudSync: MVP feature roadmap (tracking) | enhancement, cloudsync, mvp | looks done-but-open | All children #1392-#1414 closed; only #1415 (post-MVP, now #364) open. Close once #364 re-tracked. | S |
| #364 (was 1415) | Google Drive and Dropbox providers | enhancement, cloudsync, post-mvp | not started | See the notes below the table. | L per provider |
| 1033 | Update Source Generators to add XML docs to registration methods | enhancement | looks stale | No source-generator csproj found. Verify, close as not applicable. | S |
| 1749 | Configurable throttling suggestion threshold (post-MVP) | cloudsync | not started, blocked | See the notes below the table. | S |
| #365 (was 1549) | Detect local folder renames, send one move | cloudsync | not started | File-level rename detection exists (`SyncEngine/CanonicalStateBuilder.cs:51-62`, `RenameDetector.DetectLocal`). Folder move-by-hash and single remote move plan absent. Mass-deletion guard still applies. | M |
| #366 (was 1518) | Workflow telemetry and log-level routing | cloudsync | partial | See the notes below the table. | M |
| #367 (was 1466) | macOS support | cloudsync | not started | No macOS/LaunchAgent code. Needs notifications, LaunchAgent autostart, log paths. | M-L |
| #368 (was 1465) | Per-folder sync status badge on folder tree | cloudsync | not started (tray badge partial) | See the notes below the table. | M |
| #369 (was 1464) | Rebuild index and baseline after failed integrity check | cloudsync | partial | Integrity check + recovery mode exist (`TestsIntegration/IntegrityCheckShould.cs`). No rebuild from fresh delta enumeration. | M-L |
| #370 (was 1552) | Download pass loads whole remote index and baseline into memory | cloudsync | not started (unverified) | `Daemon/Paging.cs` used by query handlers; download-plan loader not located by name. Measure on large account (#1414). | M |

Notes:

- #364 (was 1415): Port seams exist (`Ports/ProviderAccount.cs`, `ProviderDeltaPage.cs`); only OneDrive wired.
  Hard-coded OneDrive leaks: `Daemon/ConnectAccountHandler.cs:43,51`, `ProvidersQuery.cs:39` (`ApplicationConstants.OneDriveProviderType`).
  Needs provider-keyed registration.
  Split per provider.
- 1749: Depends on #1463 suggestion logic (10 throttle events / 10 min); that logic not located. Check #1463 shipped. Then add bounded options under Settings concurrency (`UI/ViewModels/Screens/SettingsViewModel.cs`).
- #366 (was 1518): OTLP export exists (`Observability/TelemetryServiceCollectionExtensions.cs`). Missing: Azure Monitor / `APPLICATIONINSIGHTS_CONNECTION_STRING`, Debug vs Release routing, low-cardinality workflow metrics (startup, sign-in, folder browse, overview refresh).
- #368 (was 1465): Tray conflict badge exists (`UI/Tray/TrayIconPixels.cs`). `UI/ViewModels/FolderRowKind.cs` has only Folder/Loading/Error/More. Needs sync-state on folder node (`FolderTreeViewModel.cs`) plus badge.

Could close: #1416 (after #364 re-tracked), #1033 (verify no generator). Check #1463: throttle suggestion logic not found in source.

Excluded (14): test-only 4 (#1924, #1925, #1926, #1707); chore/ci/sonar 2 (#1939, #1699); other-app bugs 3 (#1581, #1582, #1587); other-app refactor 1 (#1586); shared-lib refactor 1 (#1519 C# 15 union for `Option<T>`); other-app features 3 (#857, #872, #854).

Method: `gh` + graphify + grep. "Not found" = not located, not proof of absence.
