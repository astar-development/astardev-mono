# CloudSync duplicate detection: slices

PRD: [cloudsync-duplicate-detection.md](cloudsync-duplicate-detection.md).
Status: Issues created. Epic #522. Date: 2026-12-04.

## Epic

Title: CloudSync duplicate detection (byte-identical, first slice).

Summary: a Duplicates screen lists groups of byte-identical synced files per
account from stored hashes. The user picks copies to remove; the Daemon
re-checks them and moves them to the Linux desktop trash, and sync removes them
from OneDrive.

Goals: see duplicate groups and wasted space; remove chosen copies recoverably;
no extra file reads or hashing.

Out of scope: near-duplicates, automatic deletion, ignored groups, cross-account
duplicates, unsynced or cloud-only files, delete on Windows or macOS, other file
management, the web scraper.

Definition of done: every slice merged, epic acceptance checklist ticked with
evidence, manual checks run by the owner.

## Order

| Wave | Slice | Blocked by | Parallel with | Est. files |
|------|-------|------------|---------------|------------|
| 1 | S1 (#523) List duplicate groups | none | none | 26 |
| 2 | S2 (#524) Filter groups | S1 | S3 | 12 |
| 2 | S3 (#525) Remove copies to trash | S1 | S2 | 24 |

Critical path: S1 then S3.

S2 and S3 both edit `DuplicatesViewModel`, `DuplicatesView.axaml`, the
`Duplicates.json` files and the IPC query records. Expect trivial merge
conflicts; whichever merges second rebases.

## Slices

### S1: List duplicate groups

Goal: a Duplicates screen on the rail shows byte-identical groups per account,
ordered by wasted space, paged, with thumbnails and an unhashed-file count.

PRD requirements: 1, 2, 3, 4, 5, 6, 8, 17 (query part), 18, 19, 20.

Scope in: `IDuplicateStore` port and criteria/page records in Ports; SQLite
store in Persistence with one EF migration adding an index on snapshot `Size`
and `Hash`; Daemon `DuplicateGroupsQuery` and `DuplicateRoutes`; IPC
`GetDuplicateGroups` query and views (group paging and copy paging); UI
`ScreenId.Duplicates`, rail entry, `DuplicatesViewModel`, `DuplicatesView`,
thumbnails reused from Search; `Duplicates.json` in `en-GB` and `es-ES`;
architecture doc 07 and 19 updates.

Scope out: filters (S2), selection and delete (S3).

Acceptance criteria: PRD criteria 1, 2, 3, 4, 5, 7 and 14 (query part).

Conflict hotspots: `PersistenceServiceCollectionExtensions.cs`,
`DaemonServiceCollectionExtensions.cs`, `ScreenId.cs`, `ScreenIds.cs`,
`Navigation.json`, the migrations snapshot, `FakeIpcClient.cs`.

Depends on: none.

Verification:

| Criterion | Check | Where |
|-----------|-------|-------|
| 3 copies, wasted 2x size | Test | `DuplicateStoreShould.GroupIdenticalFilesInOneAccount` |
| Cross-account not grouped | Test | `DuplicateStoreShould.NotGroupFilesInDifferentAccounts` |
| Empty and unhashed excluded, counted | Test | `DuplicateStoreShould.ExcludeEmptyAndUnhashedFiles`, `CountUnhashedFiles` |
| Same path via two jobs | Test | `DuplicateStoreShould.TreatOnePathUnderTwoJobsAsOneFile` |
| No content read | Test | `DuplicateGroupsQueryShould.ReadNoFileContent` |
| Order by wasted space | Test | `DuplicateStoreShould.OrderGroupsByWastedSpace` |
| Paging of groups and copies | Test | `DuplicateStoreShould.PageGroupsAndCopies` |
| Index used | Test | `DuplicateStoreShould.UseTheSizeHashIndex` |
| Recovery refuses query | Test | `DuplicateGroupsQueryShould.RefuseInRecoveryMode` |
| IPC round trip | Test | `DuplicateMessagesShould.RoundTrip` |
| Screen shows groups | Test | `DuplicatesViewModelShould.ShowGroupsFromTheDaemon` |
| Keys in both cultures | Gate | localisation tests in UI.TestsUnit |
| Screen looks right | Manual | see below |

Store tests live in `AStarDev.CloudSync.Persistence.TestsUnit`, query tests in
`AStarDev.CloudSync.Daemon.TestsUnit/Search`, IPC tests in
`AStarDev.CloudSync.IPC.TestsUnit/Search`, view model tests in
`AStarDev.CloudSync.UI.TestsUnit/Duplicates`. Run one class with `dotnet test
--project <path/to/Tests.csproj> --filter-class "<Namespace.Class>"`.

Manual (needs a person):

1. Run the Daemon with `CloudSync__Provider=Fake` and copy one file twice inside
   the sync root.
1. Open Duplicates. Expect one group of three copies, wasted space twice the
   file size, thumbnails for images.

Tests to write first: every Test row above.

Definition of done:

- [ ] `dotnet build` passes.
- [ ] `dotnet test --solution AStarDev.slnx --filter-not-namespace
  "*Integration*"` passes.
- [ ] Listed checks pass; manual check run.
- [ ] No unrelated files changed.
- [ ] PRD criteria 1-5, 7 and 14 (query) covered.
- [ ] PR description shows command output and test counts.

### S2: Filter groups

Goal: narrow the list by file name, minimum size and category.

PRD requirements: 7.

Scope in: filter fields on the IPC query and port criteria, store filtering (a
group matches when any copy matches), filter controls on the screen, localised
labels.

Scope out: delete.

Acceptance criteria: PRD criterion 6.

Conflict hotspots: `DuplicatesViewModel.cs`, `DuplicatesView.axaml`,
`Duplicates.json`, `GetDuplicateGroups.cs` (shared with S3).

Depends on: S1.

Verification:

| Criterion | Check | Where |
|-----------|-------|-------|
| Name filter | Test | `DuplicateStoreShould.FilterGroupsByName` |
| Size filter | Test | `DuplicateStoreShould.FilterGroupsByMinimumSize` |
| Category filter | Test | `DuplicateStoreShould.FilterGroupsByCategory` |
| Any copy matches | Test | `DuplicateStoreShould.KeepWholeGroupWhenOneCopyMatches` |
| Controls send filters | Test | `DuplicatesViewModelShould.SendFiltersToTheDaemon` |

Tests to write first: every Test row above.

Definition of done: as S1, with PRD criterion 6 covered.

### S3: Remove copies to the trash

Goal: the user selects copies, confirms, and the Daemon moves them to the Linux
desktop trash after re-checking them.

PRD requirements: 9, 10, 11, 12, 13, 14, 15, 16, 17 (delete part).

Scope in: `IFileTrash` with a `gio trash` implementation (Linux only) in the
Daemon; IPC `RemoveDuplicateCopies` command and per-file result view; Daemon
handler that refuses a request removing every copy, re-checks size and hash of
selected and kept copies, trashes, records an audit entry per file and continues
past failures; UI selection (last copy cannot be selected), confirmation dialog
with count, size and OneDrive warning, results display, delete disabled with a
reason off Linux or when `gio` is missing; integration test that a trashed file
leads to `DeleteRemote` and a concurrent remote edit gives a conflict.

Scope out: Windows and macOS trash.

Acceptance criteria: PRD criteria 8-13 and 14 (delete part).

Conflict hotspots: as S2, plus `DaemonServiceCollectionExtensions.cs` and
`Errors` codes.

Depends on: S1.

Verification:

| Criterion | Check | Where |
|-----------|-------|-------|
| Last copy not selectable | Test | `DuplicatesViewModelShould.KeepTheLastCopyUnselectable` |
| Daemon refuses all copies | Test | `RemoveDuplicateCopiesHandlerShould.RefuseRemovingEveryCopy` |
| Cancel changes nothing | Test | `DuplicatesViewModelShould.SendNothingWhenConfirmationIsCancelled` |
| Stale group untouched | Test | `RemoveDuplicateCopiesHandlerShould.RemoveNothingWhenAKeptCopyChanged` |
| Failure reported, others go on | Test | `RemoveDuplicateCopiesHandlerShould.ContinueAfterAFailure` |
| Trash failure keeps file | Test | `GioFileTrashShould.LeaveTheFileWhenTrashFails` |
| Audit entry per file | Test | `RemoveDuplicateCopiesHandlerShould.RecordAnAuditEntryPerFile` |
| Recovery refuses delete | Test | `RemoveDuplicateCopiesHandlerShould.RefuseInRecoveryMode` |
| Disabled off Linux | Test | `DuplicatesViewModelShould.DisableDeleteOffLinux` |
| Trashed file deleted remotely | Test | `DuplicateRemovalShould.PlanDeleteRemoteAfterTrash` (Daemon.TestsIntegration) |
| Remote edit gives conflict | Test | `DuplicateRemovalShould.RaiseConflictWhenRemoteChanged` (Daemon.TestsIntegration) |
| Real trash and OneDrive | Manual | see below |

Manual (needs a person):

1. With the fake provider, create a duplicate, open Duplicates, select one copy
   and confirm. Expect it in the GNOME Files trash, restorable.
1. Try to select every copy. Expect the last one to stay unselectable.
1. With a real OneDrive account, repeat step 1. Expect the remote copy gone
   after the next sync and present in the OneDrive recycle bin; record the
   result in the PR (the PRD marks this unverified).
1. Trash a copy on a second mounted drive. Expect it in that drive's trash.

Tests to write first: every Test row above.

Definition of done: as S1, plus `dotnet test --project
apps/desktop/AStarDev.CloudSync/AStarDev.CloudSync.Daemon.TestsIntegration/AStarDev.CloudSync.Daemon.TestsIntegration.csproj`
passes and PRD criteria 8-13 and 14 (delete) covered.

## Epic acceptance

- [ ] PRD 1 three copies, wasted space: S1 `GroupIdenticalFilesInOneAccount`.
- [ ] PRD 2 cross-account: S1 `NotGroupFilesInDifferentAccounts`.
- [ ] PRD 3 stored hash, no reads: S1 `ReadNoFileContent`.
- [ ] PRD 4 empty and unhashed: S1 `ExcludeEmptyAndUnhashedFiles`.
- [ ] PRD 5 two jobs one folder: S1 `TreatOnePathUnderTwoJobsAsOneFile`.
- [ ] PRD 6 filters: S2 filter tests.
- [ ] PRD 7 paging: S1 `PageGroupsAndCopies`.
- [ ] PRD 8 last copy: S3 view model and handler tests.
- [ ] PRD 9 cancel: S3 `SendNothingWhenConfirmationIsCancelled`.
- [ ] PRD 10 stale group: S3 `RemoveNothingWhenAKeptCopyChanged`.
- [ ] PRD 11 trash, remote delete, audit: S3 tests and manual steps 1 and 3.
- [ ] PRD 12 trash failure: S3 `LeaveTheFileWhenTrashFails`.
- [ ] PRD 13 Windows: S3 `DisableDeleteOffLinux`.
- [ ] PRD 14 recovery: S1 and S3 `RefuseInRecoveryMode`.
- [ ] PRD 15 gates: CI green on every slice.

Independent verifier prompt: "Check each criterion in the epic acceptance
checklist against the merged code on `main`. Run the named tests. Report pass or
fail per criterion with evidence. Change nothing."

## Assumptions and decisions

Interview 2026-12-04:

- Trash uses `gio trash`; delete is disabled with a reason when `gio` is
  missing.
- Three slices: list, filters, delete; S2 and S3 in parallel.
- S1 adds an EF migration with a `Size`/`Hash` index.
- Real trash and OneDrive removal are checked manually by the owner.

Defaults taken:

- File counts are estimates.
- Test class and method names are proposals; implementers may adjust wording but
  keep one test per row.
- PRD criteria are numbered in the order they appear in the PRD's acceptance
  list.
