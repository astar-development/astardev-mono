# Design

## Context

See `proposal.md` for the reasons. What shapes the approach, measured on the owner's library on 2026-12-27:

- CloudSync holds 45,689 terms and about 4.4 million tags on 538,824 files; 535,724 of those files are already in the photo manager's index.
- 1,065,565 tags are user tags, which other programs mostly sent. A reclassify cannot rebuild them, so losing them is permanent.
- The photo manager calls the daemon for search, statistics, its AI vocabulary and to store place, people and AI tags. The scraper calls it to store tags.
- CloudSync's duplicate removal only moves files to the trash; its sync then deletes them from the cloud. The photo manager can do the same with no CloudSync request.
- The IPC transport in `AStarDev.CloudSync.IPC` can host a server on any socket path, so the photo manager can reuse it.

## Goals / Non-Goals

**Goals:**

- No user tag is lost, and nothing is dropped from CloudSync until the owner has checked the copy.
- `main` stays usable after every merged step.

**Non-Goals:**

- Changing how classification, suggestions or search matching behave; the code moves with its tests.
- Tags that survive a file getting a new CloudSync identity (see Risks).

## Decisions

- **The engine moves into the photo manager project, under `Classification/`.**
  It has one user, so a separate library is not needed. CloudSync's `ItemId`, `TermId` and store ports are replaced by plain ids and the photo manager's `PhotoDatabase`.
  Referencing CloudSync's `Classification` project was rejected: it would keep the module alive in CloudSync.
- **Tags live in link tables, not JSON columns.**
  `photos.db` gets `Categories`, `Terms` and `FileTags` (item, term, origin), with the `(TermId, ItemId)` index that made CloudSync's search fast.
  The `TermIds`, `Categories` and `Places` columns on `Photos` are dropped at cut-over, and album rules and the memory picker query the links instead.
- **Term ids are kept in the copy**, so album rules that name a term keep working.
- **Every file goes in the existing `Photos` table with a `Kind` column, behind an EF query filter that hides other files.**
  Screens and workers stay photo-only unless they opt out, so a forgotten query is safe. Raw SQL ignores the filter, so each raw query is checked and tested.
  A separate table was rejected: search, statistics, tags and exact duplicates would each need two queries.
- **Only user tags are copied; automatic ones are recomputed.**
  A temporary daemon query pages through user tags by item and term id. It is removed with the rest of classification. Categories and terms come from the existing export.
  Reading `cloudsync.db` directly was rejected, because the database belongs to the daemon.
- **The switch happens in one pull request.**
  The copy, the local tag stores, local search and statistics, and the scraper's new target go live together.
  If the scraper kept sending to CloudSync after the copy, those tags would be missed.
- **Tagging messages move to a small `AStarDev.PhotoManager.Contracts` project**, so the scraper does not reference the photo manager app.
  The socket is `$XDG_RUNTIME_DIR/astardev-photomanager/photomanager.sock`, overridable with `PhotoManager:SocketPath`, which Aspire sets for both.
- **"Outside every synced folder" is worked out from CloudSync's sync jobs and scopes.** When CloudSync cannot be asked, the answer is "not yet known", so the scraper never drops a tag by mistake.
- **Duplicates are compared byte for byte with a kept copy**, not hashed. It needs no QuickXorHash code from the sync engine and is the stronger check.
  The device and inode of both files are compared first, because a linked folder, a bind mount or a hard link can give one file two paths, and trashing the "copy" would then take the only one.
- **The kept copy is always the set's keeper**, so "never the last copy" needs no count: to remove the keeper, the user first keeps another copy.
- **Online-only files are in no exact set.** CloudSync sends a hash only for files on disk, as its own duplicate search did, so the screen gives their number instead.
- **`FileSearch` stays in CloudSync's database** with only the columns the file listing needs. Its category columns and triggers are dropped with the classification tables.
- **`ListImageFiles` keeps its name** and gains an option for other files. Renaming it would change every client for no behaviour.

## Risks / Trade-offs

- [User tags lost when tables are dropped] → the drop is the last pull request, blocked on the owner comparing the counts the photo manager shows with CloudSync's and keeping a copy of `cloudsync.db`.
- [CloudSync gives files new ids, for example after its database is rebuilt or an account is removed and added again] → the photo manager then drops the old files and their user tags. Today's CloudSync loses them the same way, so this is not worse, but it is now the only copy.
- [A file is deleted and later created again at the same path] → the photo manager drops its user tags with the file, where CloudSync kept them for a file that was only local.
- [The photo manager must run for tags to be stored and files classified] → it already lives in the tray, and the scraper's queue waits.
- [First start is heavy: a full listing, about 1.07 million tags copied and about 3.3 million recomputed] → batches with short write transactions, progress shown, and a volume test on a seeded database.
- [Photo screens show documents through a raw SQL query] → a test indexes one document and checks every screen's query.
- [The CloudSync database keeps its size after the drop] → freed pages are reused; the runbook gives the `VACUUM` step for a stopped daemon.

## Migration Plan

1. Merge groups 1 to 6: nothing changes for the user except the file index growing to every file.
2. Merge group 7. The owner updates and starts the daemon, photo manager and scraper together; the copy runs once.
3. The owner checks counts and spot-checks searches, and uses it for a few days (group 9).
4. Merge groups 10 and 11.

Rollback before step 4: revert group 7; CloudSync still holds its terms and tags as they were at the copy, and tags added since are lost unless they are sent again.
Rollback after step 4: restore the kept copy of `cloudsync.db`, then let CloudSync sync again.
