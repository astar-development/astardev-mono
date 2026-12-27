# 25 File Classification

> **CloudSync no longer classifies files.**
> The photo and file manager holds the categories, terms and tags, and does the searching, the statistics and the duplicate removal.
> That behaviour is specified in [`photo-manager/classification`](../behaviour/photo-manager/classification.md) and the other `photo-manager` specs.
> This document keeps the reasoning. Where they disagree, the specs win.

## Why It Left CloudSync

Classification is a view over synced files, not a sync input, and nothing in reconciliation ever read it.
Keeping it in the daemon made every index write heavier, and in a large library its tables took most of the database.
CloudSync now only syncs accounts, and gives other programs the file listing (`ListImageFiles`) and, for one copy, the terms and tags it still holds.

## What Was Removed

The `DropClassification` migration drops the triggers and state of classification, and leaves `FileSearch` with only the name and size the file listing reads.
It keeps `Categories`, `Terms` and `FileLinks` with every row, because they hold what the user made, and a migration cannot know whether it was copied.
Only the user deletes them, by hand, after checking the copy (see the [observability runbook](../runbooks/cloudsync-observability.md#delete-the-old-classification-tables)).
`ClassificationState` goes, because it only held the version of the shipped seed and when the last run finished.
An early form of the migration dropped the three tables too, so a database can be without them.
They are therefore not in the EF model: the daemon reads them in SQL, and works the same whether they are there or not.

It cannot be undone: `Down` refuses, and going back means restoring a copy of `cloudsync.db` from before it ran.
It does not mark any file as changed, so the photo and file manager does not list the whole library again.
The photo and file manager copies the terms and the user's tags once, from a CloudSync that still holds them.
From a CloudSync without them it copies nothing and starts from its own shipped terms.

The kept tables cost disk space, about 1.3 GB in a large library, and a little time when files are removed.
Syncing neither reads nor writes them otherwise.

## Reasoning That Still Holds In The Photo And File Manager

- Tags key on the item, not the path, because a path changes on every rename or move and the item identity does not.
- The user's choices always win: automatic tags are recomputed freely, so they never overwrite what the user chose.
- Another program may add missing categories and terms but never change existing ones, so it cannot undo a user's edit.
- Removing a duplicate deletes data on both sides, so the last copy can never be removed, and nothing is removed if a copy changed since it was listed.

## Design Constraints

- No CloudSync module may classify, tag or search files again; a program that needs that asks the photo and file manager.
- No migration or code may drop, empty or change `Categories`, `Terms` or `FileLinks`.
  A tag goes with its row in `Items`, so a migration that rebuilds `Items` must run with foreign keys off.
- The 9000 block of log event ids belonged to the removed module. Do not reuse it, so old logs stay unambiguous.

## Related Documents

- 07 Daemon and UI IPC contract: the file listing.
- 11 Solution structure and module boundaries.
