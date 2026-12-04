# CloudSync duplicate detection

Source: owner interview, 2026-12-04 (no idea doc). Status: Draft. Date:
2026-12-04.

## Problem

A user with a large synced library cannot see which files are stored more than
once. CloudSync already records a content hash for local files, but no screen or
query uses it to find copies. A planned web scraper app will add many images,
which makes this more pressing.

## Goals

- The user sees groups of byte-identical synced files and the space they waste.
- The user chooses which copies to remove, and can recover them.
- No file is read or hashed a second time just to find duplicates.

## Non-goals

- Near-duplicate images (resized or recompressed). A later slice.
- Automatic or rule-based deletion.
- Permanently ignoring a group.
- Duplicates across accounts. Copies in two accounts are treated as intentional.
- Files in folders CloudSync does not sync, and files that are only in the
  cloud.
- Delete on Windows or macOS.
- Move, rename and other file management.
- The web scraper app.

## Current state

- `LocalObserver.FingerprintChangedAsync` computes a `QuickXorHash` for new or
  changed local files, and `ItemSnapshotEntity.Hash` is a nullable column.
- `ItemEntity` holds `LocalPath` and `IsOnDisk`; the job holds `LocalRootPath`
  and the account.
- File search is the nearest pattern: `FileSearchStore`, `SearchRoutes`, the
  `SearchFiles` IPC query and `SearchViewModel` with thumbnails.
- A local delete is planned as `DeleteRemote`. The executor refuses to delete
  the remote item while the file is still on disk.
- `CreateSyncJobHandler` only checks that a local root is absolute and exists,
  so two jobs may cover the same folder.
- Nothing moves a file to the desktop trash.

## Requirements

1. Must: a duplicate group is two or more files on disk, in the same account,
   with equal size and equal local content hash.
1. Must: empty files and files without a local hash are left out.
1. Must: the same absolute path reached through two sync jobs counts as one
   file.
1. Must: finding groups uses stored data only and reads no file content.
1. Must: a new Duplicates screen on the navigation rail lists groups, ordered by
   wasted space (size times the number of extra copies), with the total shown.
1. Must: each copy shows its path, size, account and categories, with a
   thumbnail for images as on the Search screen.
1. Must: groups can be filtered by file name, minimum size and category; a group
   matches when any of its copies matches.
1. Must: the list is paged so that no IPC reply exceeds the frame limit, and a
   large group is paged too.
1. Must: the user selects copies and confirms before anything is removed; the
   confirmation states the file count, the size, and that the files will also be
   deleted from OneDrive.
1. Must: at least one copy in every group cannot be removed, enforced by both
   the UI and the Daemon.
1. Must: the Daemon performs the delete, and just before it checks that each
   selected file and at least one kept copy still match the group's size and
   hash; otherwise it removes nothing from that group.
1. Must: removal moves the file to the desktop trash, including for folders on
   other mounted drives; when that is not possible the file stays, and CloudSync
   never deletes it permanently instead.
1. Must: after removal the normal sync pipeline deletes the remote copy; this
   feature calls no provider delete itself.
1. Must: each file reports success or a reason for failure, and one failure does
   not stop the other groups.
1. Must: on platforms other than Linux the screen lists groups and delete is
   disabled with an explanation.
1. Must: every removal is recorded in the audit trail.
1. Must: a database in recovery mode refuses both the query and the delete.
1. Should: the screen says how many on-disk files have no hash yet, so an empty
   result is not mistaken for a complete one.
1. Must: new UI strings exist in `en-GB` and `es-ES`, errors have codes and help
   links, logging uses `LoggerMessage`, and public members have XML docs.
1. Must: tests are written first, module boundaries pass the architecture tests,
   and the IPC and navigation architecture docs are updated.

## Acceptance criteria

- [ ] Given three identical files in one account, when Duplicates opens, then
  one group shows three copies and wasted space of twice the size (1, 5, 6).
- [ ] Given identical files in two accounts only, then no group appears (1).
- [ ] Given a stored hash, when groups are listed, then no file content is read
  (4).
- [ ] Given two empty files, or two files without a hash, then no group appears
  and the unhashed count includes the latter (2, 18).
- [ ] Given two jobs over the same folder and one file in it, then no group
  appears (3).
- [ ] Given a name, size or category filter, then only matching groups show (7).
- [ ] Given more groups or copies than one page holds, then all are reachable
  (8).
- [ ] Given a group, when the user tries to select every copy, then the last one
  cannot be selected, and a Daemon request naming all copies is refused (10).
- [ ] Given the confirmation is cancelled, then no file changes (9).
- [ ] Given the kept copy was edited or removed after listing, when delete runs,
  then nothing in that group is removed and the reason is shown (11, 14).
- [ ] Given a confirmed delete on Linux, then the file is in the desktop trash,
  the next sync removes it from OneDrive and the audit trail lists it (12, 13,
  16).
- [ ] Given a location where trashing fails, then the file is still in place
  (12, 14).
- [ ] Given Windows, then groups list and delete is disabled with a reason (15).
- [ ] Given recovery mode, then the query and the delete are refused (17).
- [ ] The build, unit, architecture and localisation tests pass (19, 20).

## Constraints and decisions

Decided in the 2026-12-04 interview:

- Screens live in the CloudSync UI and cover synced files only.
- The Daemon stays the only owner of the database; the UI talks to it over IPC.
- First slice matches byte-identical files only.
- The user picks what to delete; at least one copy is always kept.
- Duplicates are per account.
- Delete goes to the local desktop trash; Linux only in this slice.
- Noise control is filters only; no new "ignored group" data.

Found in code: grouping needs an index or query shape that suits a large item
table, which may need a migration.

## Risks

- Data loss: a stale index could name the last real copy. Requirements 3, 10, 11
  and 12 guard against it.
- Remote loss: removal also deletes from OneDrive. Recovery relies on the
  desktop trash or the OneDrive recycle bin; the latter has not been verified
  for this provider call.
- A file changed in the cloud before the delete syncs should surface as a
  conflict, as the reconciliation decision table describes. This path needs a
  test.
- If sync is paused, the remote copy stays until it resumes.

## Open questions

None.
