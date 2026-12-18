# Design

## Context

See proposal.md - Why.
The startup sequence in doc 14 was compared with `AStarDev.CloudSync.Daemon/Startup`, `IpcHostedService` and their tests.
File statistics and image listing have no doc; they were specified from `AStarDev.CloudSync.IPC` (`Statistics`, `Images`), `AStarDev.CloudSync.Daemon` (`Statistics`, `Images`), the Persistence stores and their tests.
Same rule as the earlier layers: the specs describe the code as built, and each disagreement is listed under Conflicts for Review.

## Goals / Non-Goals

**Goals:**
- Every SHALL in the two new specs is true of the code today.
- Every doc/code disagreement found is listed with evidence for a per-item decision.
- Doc 14 keeps composition rationale and loses only its startup behaviour.

**Non-Goals:**
- Fixing any conflict found.
- Composition, DI lifetimes, typed configuration and test composition in doc 14: they are design rules for code, not behaviour a client sees, so they stay in the doc.
- Restating what other specs already say about startup: the status gate (`daemon-ipc`), requeuing (`operation-execution`), recovery mode (`error-recovery`), the open-conflict metric (`observability`), the seed (`file-classification`). `daemon-startup` points at them.
- Autostart and systemd user units: not built.
- The PhotoManager's own use of these queries: it is a separate app with its own behaviour.

## Decisions

### Startup is its own capability
Startup touches five existing specs, but none owns the order, which failures stop the daemon, and which it only logs.
`cloudsync/daemon-startup` owns those and links to the others, so no requirement is stated twice.

### Statistics and image listing share one capability
Both are read-only queries for other programs, share one definition of an image, and are routed together (`StatisticsRoutes`).
`cloudsync/file-statistics` keeps the contract the PhotoManager depends on in one place.

### Frame-size budget stays out of the spec
The spec says a page is cut short when it would not fit one IPC message; the byte budget and per-file estimate in `ImageFilesQuery` are implementation detail.

## Conflicts for Review

**H1 - Seven stages, not six (low).**
Doc 14: six stages, with the status channel opened inside stage 1.
Code: seven registered stages; "Open status channel" is its own stage after "Process start" (`StartupServiceCollectionExtensions`).
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**H2 - State recovery reconnects accounts only (medium).**
Doc 14: stage 3 loads provider state, sync jobs, pending operations and open conflicts.
Code: `StateRecoveryStage` reconnects each stored account silently and marks it connected or needing reauthentication; jobs are read and the conflict count refreshed in background services; pending operations need no loading because the queue is durable
(`StateRecoveryShould`, `BackgroundServicesStageShould`).
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**H3 - Queue recovery requeues, it does not mark failed (medium).**
Doc 14: stage 4 finds running operations, marks them failed, then requeues eligible work.
Code: every running operation returns to pending with reason "Interrupted by a daemon restart.", keeping its attempt count; dead letters stay (`QueueRecoveryStageShould`). `operation-execution` already says this.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**H4 - Background services resume jobs, not polling services (medium).**
Doc 14: stage 5 starts the operation scheduler, operation workers, provider polling and delta processing.
Code: `BackgroundServicesStage` starts the scheduler (paused when the user left sync paused), refreshes the open-conflict count, then resumes the crawl and local observation of each enabled job; a job that fails to resume is logged and startup continues.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; the test named for "every stored job" was renamed and now also checks a disabled job is not crawled.

**H5 - Doc 14's hosted service names mostly do not exist (low).**
Doc 14 lists `QueueSchedulerService`, `DeltaProcessingService`, `ProviderHealthService`, `RecoveryService`.
Code: only `DeltaProcessingService` exists (SyncEngine); the hosted services are `StartupHostedService`, `IpcHostedService`, `QueuePublisher`, the telemetry services and three pruning services.
Proposed: replace the list in doc 14 with the rule it illustrates (one responsibility per hosted service), without names.
Decision (user, 2026-12-18): drop the names from doc 14 and keep the rule; no follow-up.

**H6 - File statistics and image listing have no doc (info).**
No architecture doc describes `GetFileStatistics` or `ListImageFiles`; they exist for the PhotoManager (epic #622).
Proposed: accept code; `cloudsync/file-statistics` is specified from code and tests.
Decision (user, 2026-12-18): accept code; no follow-up.

**H7 - Statistics answer in recovery mode; the listing does not (low).**
Code: `ImageFilesQuery` refuses in recovery mode (`ImageFilesQueryShould.RefuseInRecoveryMode`); `FileStatisticsQuery` has no such check, so it reads a database the integrity check flagged.
The spec states only the listing's refusal.
Proposed: accept code; optionally raise a sail to refuse statistics in recovery mode too.
Decision (user, 2026-12-18): accept code; no sail raised.

## Test Evidence

All mapped classes pass (2026-12-18): Daemon.TestsUnit 77, Daemon.TestsIntegration 20, Persistence.TestsUnit 27, IPC.TestsUnit 11; 135 tests.

`cloudsync/daemon-startup`:
- Stages run in a fixed order: `StartupSequenceShould` (runs the registered stages, logs each through the generated messages), `IpcHostedServiceShould.map_every_route_group_before_reporting_running`.
- A failed stage stops the daemon: `StartupSequenceShould.stop_and_report_when_an_early_stage_fails`, `stop_when_cancelled`; `StartupHostedServiceShould`; `StartupErrorShould.expose_a_code_and_link`.
- One daemon per instance lock: `ProcessStartStageShould`; `DaemonServiceCollectionExtensionsShould` (second daemon fails at "Process start").
- Status channel opens after the lock: `StatusChannelStageShould`.
- Startup progress: `StartupProgressShould`, `StateRecoveryShould.report_each_account_it_signs_in_to`, `IpcHostedServiceShould.report_the_daemon_running_once_every_handler_is_mapped`.
- Preparing the database: `InfrastructureInitialisationStageShould`.
- Stored accounts are reconnected: `StateRecoveryShould`.
- Interrupted operations are recovered: `QueueRecoveryStageShould`.
- Sync resumes: `BackgroundServicesStageShould` (enabled jobs crawled and disabled jobs not, local observation, scheduler started).
- Recovery mode starts without sync work: `InfrastructureInitialisationStageShould.not_seed_classification_in_recovery_mode`, `QueueRecoveryStageShould.skip_a_database_in_recovery_mode`.

`cloudsync/file-statistics`:
- File statistics, new files, size bands and largest files, types and categories: `FileStatisticsStoreShould`, `FileStatisticsQueryShould`, `FileStatisticsQueriesShould`, `FileStatisticsMessagesShould`.
- What counts as an image: `FileStatisticsQueryShould.ask_for_image_extensions_only_when_images_only_is_set`, `ImageFilesQueryShould.AddTheVideoExtensionsWhenVideosAreAskedFor`, `ImageFilesQueriesShould.list_videos_too_only_when_asked`.
- Image file listing, pages, incremental listing, full resync: `ImageFileStoreShould`, `ImageFilesQueryShould`, `ImageFilesQueriesShould`, `ImageFilesVolumeShould` (half a million images), `ImageFileMessagesShould`.

Gaps (scenarios or clauses with no test):
- No test asserts the registered stage order; `StartupSequenceShould` only checks the registered stages succeed.
- Sync resumes: starting paused after the user paused, one job failing to resume, an unreadable conflict count, and an unreadable job list.
- Recovery mode in state recovery and background services; no end-to-end start in recovery mode.
- The stage's own enabled filter: removing it still passes `BackgroundServicesStageShould`, because the crawl runner also skips disabled jobs; local observation of a disabled job is not checked.
- Statistics in recovery mode (H7): unspecified and untested.

## Open Questions

- None beyond the conflict decisions.
