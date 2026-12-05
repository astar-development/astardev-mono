# Wallhaven scraper app: slices

PRD: [wallhaven-scraper.md](wallhaven-scraper.md). Status: Draft plan. Date:
2026-12-05.

## Epic

Title: Wallhaven scraper app. Epic: #533.

Summary: port the owner's Wallhaven scraper into this repo as its own Avalonia
app with a small scraper-only database. Downloads land in synced Pictures
folders and their Wallhaven tags become CloudSync terms through a new Daemon IPC
command, queued when the Daemon is down.

Goals: scrape Hot, Top and Categories again; find downloads in CloudSync by tag;
no second file index.

Out of scope: subscriptions, browser login and dead settings, preview, Clear
Downloads, near-duplicates, hash-based download checks, direct CloudSync
database access, plug-ins.

Definition of done: every slice merged, epic acceptance checklist ticked with
evidence, manual checks run by the owner.

## Order

| Wave | Slice | Blocked by | Parallel with | Est. files |
|------|-------|------------|---------------|------------|
| 1 | S1 (#534) Tag files by path | none | S2 | 18 |
| 1 | S2 (#535) Scraper app and settings | none | S1 | 28 |
| 2 | S3 (#536) Categories scrape | S2 | none | 28 |
| 3 | S4 (#537) Hot, Top, tag flags | S3 | S5 | 16 |
| 3 | S5 (#538) Send tags to CloudSync | S1, S3 | S4 | 20 |

Critical path: S2 then S3 then S5.

## Slices

### S1: Tag files by path

Goal: a Daemon IPC command attaches tags to files by local path. It exists first
because S5 needs it and it is independent of the scraper.

PRD requirements: Daemon and IPC 1-7.

Scope in: IPC `TagFilesByPath` command (batch of path plus tags with text and
category name) and a per-path result query or result view, following the
duplicate-removal command-then-result pattern; `TermSource.External`; Daemon
handler that resolves a path to an item, finds or creates the category and term
ignoring case, never changes an existing term, skips ignored terms, writes links
that reclassify keeps, reports Tagged, NotYetKnown or OutsideScope per path,
refuses in recovery mode; public surface test; docs 07 and 25.

Scope out: any scraper code.

Acceptance criteria: PRD "ignored term", "user-edited term", "reclassify keeps
links", "recovery refused".

Conflict hotspots: `DaemonServiceCollectionExtensions.cs`,
`PublicSurfaceArchitectureTestsShouldEnsure.cs`, Errors codes.

Verification:

| Criterion | Check | Where |
|-----------|-------|-------|
| Ignored term untouched | Test | `TagFilesByPathHandlerShould.NotLinkAnIgnoredTerm` |
| Edited term unchanged | Test | `TagFilesByPathHandlerShould.LeaveAnExistingTermUnchanged` |
| New term External | Test | `TagFilesByPathHandlerShould.CreateNewTermsAsExternal` |
| Per-path outcome | Test | `TagFilesByPathHandlerShould.ReportUnknownAndOutOfScopePaths` |
| Links survive reclassify | Test | `TagFilesByPathHandlerShould.KeepLinksAfterReclassify` |
| Recovery refused | Test | `TagFilesByPathHandlerShould.RefuseInRecoveryMode` |
| IPC round trip | Test | `TagFilesByPathMessagesShould.RoundTrip` |
| Public surface | Gate | `AStarDev.CloudSync.TestsArchitecture` |

Handler tests live in `AStarDev.CloudSync.Daemon.TestsUnit/Classification`,
message tests in `AStarDev.CloudSync.IPC.TestsUnit/Classification`.

Tests to write first: every Test row.

Definition of done:

- [ ] `dotnet build` passes.
- [ ] `dotnet test --solution AStarDev.slnx --filter-not-namespace
  "*Integration*"` passes.
- [ ] Listed checks pass.
- [ ] No unrelated files changed.
- [ ] PR description shows command output and test counts.

### S2: Scraper app and settings

Goal: the new app starts, holds its own database, imports the owner's JSON and
edits settings, with no scraping yet.

PRD requirements: scraper 1, 2, 3, 10 (settings editor part), 11, 12;
cross-cutting 1-4.

Scope in: `apps/desktop/AStarDev.WallhavenScraper` with `.TestsUnit` and
`.TestsIntegration` in `AStarDev.slnx`; EF Core SQLite database under
`~/.config/astardev-wallhaven-scraper/` with settings, API key, search
categories with progress, person categories (seeded with the old defaults), tag
flags, downloaded and ignored ids, pending tags; legacy `scrapeConfiguration`
import that ignores credentials; export without the API key unless asked;
settings editor; architecture rule "IPC only"; plain record ids instead of
`[StrongType]`; helpers from `nuget-packages/`; `en-GB` and `es-ES` strings;
Aspire AppHost entry.

Scope out: Wallhaven calls, downloads, tag flag editor.

Acceptance criteria: PRD "owner's JSON imported", "architecture test".

Conflict hotspots: `AStarDev.slnx`, `Directory.Packages.props`,
`ArchitectureTestsShouldEnsure.cs`, `apps/Aspire/AStarDev.AppHost/AppHost.cs`.

Verification:

| Criterion | Check | Where |
|-----------|-------|-------|
| JSON import, no credentials | Test | `LegacyConfigurationImportShould.ImportCategoriesWithoutCredentials` |
| Export hides API key | Test | `ConfigurationExportShould.LeaveOutTheApiKeyByDefault` |
| API key never logged | Test | `SettingsShould.NeverLogTheApiKey` |
| IPC-only rule | Test | `ArchitectureTestsShouldEnsure.the_scraper_reaches_cloudsync_through_ipc_only` |
| Database round trip | Test | `ScraperDatabaseShould.SaveAndReloadSearchProgress` (TestsIntegration) |
| App starts | Manual | run the app, expect the main window |

Tests to write first: every Test row.

Definition of done: as S1, plus the manual start check.

### S3: Categories scrape

Goal: Categories mode downloads wallpapers into the right folders with resume.

PRD requirements: scraper 4 (Categories), 5, 6, 7, 8, 9.

Scope in: Wallhaven API client (key handler on `/api/` only, 40 a minute
limiter, 429 retry, timeouts, pacing); Categories orchestration and resume
rules; per-page skip of known and ignored ids; tag fetch with stored flags and
the famous rule; ignore rule; folder and file naming; `.part` download and
rename; recording downloaded ids; cancel that saves completed pages; Run and
Cancel on the main window.

Scope out: Hot and Top, tag flag editor, CloudSync tagging.

Acceptance criteria: PRD "complete category skipped", "changed total restarts",
"429 retried", "known id skipped", "ignored tag", "famous path".

Conflict hotspots: scraper DI composition and main window (shared with S4 and
S5).

Verification:

| Criterion | Check | Where |
|-----------|-------|-------|
| Complete skipped | Test | `CategoryScrapeShould.SkipACompleteUnchangedCategory` |
| Changed total | Test | `CategoryScrapeShould.RestartAtPageOneWhenTheTotalChanged` |
| 429 retry | Test | `WallhavenRateLimitingHandlerShould.RetryAfterTheServerDelay` |
| Key on API only | Test | `WallhavenApiKeyHandlerShould.SendTheKeyToApiPathsOnly` |
| Known id skipped | Test | `WallpaperIngestionShould.SkipAKnownWallpaperId` |
| Ignored tag | Test | `WallpaperIngestionShould.SkipAndRememberAWallpaperWithAnIgnoredTag` |
| Famous path | Test | `SaveLocationShould.UseFamousRootNameAndCategorySegments` |
| Real scrape | Manual | see below |

Manual (needs a person): with an API key and one small category, run Categories;
expect files in the configured folder named as the PRD says, and a second run
fetching nothing.

Tests to write first: every Test row.

Definition of done: as S1, plus the manual scrape.

### S4: Hot, Top and tag flags

Goal: Hot and Top modes run, and the user edits tag flags.

PRD requirements: scraper 4 (Hot, Top, order, selection), 10 (tag flag editor).

Scope in: Hot and Top orchestration from page 1 with their folder segments; mode
toggles and run order; tag flag editor (ignore, is name, famous) with `en-GB`
and `es-ES` strings.

Scope out: CloudSync tagging.

Acceptance criteria: PRD requirement 4 (Hot and Top part) and 10.

Conflict hotspots: main window, localisation files (shared with S5; whichever
merges second rebases).

Verification:

| Criterion | Check | Where |
|-----------|-------|-------|
| Hot and Top from page 1 | Test | `HotAndTopScrapeShould.AlwaysStartAtPageOne` |
| Run order and toggles | Test | `SearchOrchestratorShould.RunSelectedModesInOrder` |
| Flag edit saved | Test | `TagFlagEditorViewModelShould.SaveChangedFlags` |
| Editor looks right | Manual | open Edit Tags, change a flag, reopen |

Tests to write first: every Test row.

Definition of done: as S1, plus the manual editor check.

### S5: Send tags to CloudSync

Goal: downloaded wallpapers get their Wallhaven tags in CloudSync, now or once
the Daemon is up.

PRD requirements: scraper 13, 14, 15.

Scope in: Daemon socket path (copy of the UI rule), IPC client connection with
`GetDaemonStatus` wait; queue every non-ignored tag with its Wallhaven category
per downloaded file; send batches with `TagFilesByPath` within the frame cap;
keep NotYetKnown entries for retry, drop OutsideScope entries and entries whose
file is gone; save-root warning from `GetSyncJobs` and `GetSyncScopes`.

Scope out: anything in the Daemon.

Acceptance criteria: PRD "Daemon stopped then tags appear".

Conflict hotspots: as S4.

Verification:

| Criterion | Check | Where |
|-----------|-------|-------|
| Queued when Daemon down | Test | `PendingTagsShould.QueueWhenTheDaemonIsUnreachable` |
| Sent once recorded | Test | `PendingTagsShould.SendQueuedTagsOnceTheDaemonRecordsTheFile` |
| Missing file dropped | Test | `PendingTagsShould.DropEntriesWhoseFileIsGone` |
| Non-ignored tags with category | Test | `PendingTagsShould.SendEveryNonIgnoredTagWithItsCategory` |
| Save root warning | Test | `SaveRootCheckShould.WarnWhenOutsideEverySyncScope` |
| End to end | Manual | see below |

Manual (needs a person): stop the Daemon, scrape one wallpaper, start the
Daemon; expect its tags on the file in CloudSync search within a minute.

Tests to write first: every Test row.

Definition of done: as S1, plus the manual end-to-end check.

## Epic acceptance

- [ ] Complete category skipped: S3 `SkipACompleteUnchangedCategory`.
- [ ] Changed total restarts: S3 `RestartAtPageOneWhenTheTotalChanged`.
- [ ] 429 retried: S3 `RetryAfterTheServerDelay`.
- [ ] Known id skipped: S3 `SkipAKnownWallpaperId`.
- [ ] Ignored tag: S3 `SkipAndRememberAWallpaperWithAnIgnoredTag`.
- [ ] Famous path: S3 `UseFamousRootNameAndCategorySegments`.
- [ ] JSON import: S2 `ImportCategoriesWithoutCredentials`.
- [ ] Daemon stopped, tags later: S5 pending tag tests and manual check.
- [ ] Ignored term untouched: S1 `NotLinkAnIgnoredTerm`.
- [ ] Edited term unchanged: S1 `LeaveAnExistingTermUnchanged`.
- [ ] Reclassify keeps links: S1 `KeepLinksAfterReclassify`.
- [ ] Recovery refused: S1 `RefuseInRecoveryMode`.
- [ ] IPC-only rule: S2 architecture test.
- [ ] Gates: CI green on every slice.

Independent verifier prompt: "Check each criterion in the epic acceptance
checklist against the merged code on `main`. Run the named tests. Report pass or
fail per criterion with evidence. Change nothing."

## Assumptions and decisions

- No extra interview: the owner said "sail on" after the PRD interview; the
  PRD's last open question took its recommended default (`TermSource.External`).
- The scraper is ported from the old code and adapted, not rewritten from
  scratch.
- File counts are estimates.
