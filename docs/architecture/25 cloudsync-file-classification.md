# 25 File Classification

> **CloudSync no longer classifies files.**
> The photo and file manager holds the categories, terms and tags, and does the searching, the statistics and the duplicate removal.
> That behaviour is specified in [`photo-manager/classification`](../behaviour/photo-manager/classification.md) and the other `photo-manager` specs.
> This document keeps the reasoning. Where they disagree, the specs win.

## Why It Left CloudSync

Classification is a view over synced files, not a sync input, and nothing in reconciliation ever read it.
Keeping it in the daemon made every index write heavier, and in a large library its tables took most of the database.
CloudSync now only syncs accounts, and gives other programs one thing: the file listing (`ListImageFiles`).

## What Was Removed

The `DropClassification` migration drops the categories, terms, tags and classification state, and leaves `FileSearch` with only the name and size the file listing reads.
It cannot be undone: `Down` refuses, and going back means restoring a copy of `cloudsync.db` from before it ran.
It does not mark any file as changed, so the photo and file manager does not list the whole library again.
The photo and file manager copies the terms and the user's tags once, from a CloudSync that still holds them.
From a CloudSync without them it copies nothing and starts from its own shipped terms.

The file keeps its size after the migration; the observability runbook says how to shrink it.

## Reasoning That Still Holds In The Photo And File Manager

- Tags key on the item, not the path, because a path changes on every rename or move and the item identity does not.
- The user's choices always win: automatic tags are recomputed freely, so they never overwrite what the user chose.
- Another program may add missing categories and terms but never change existing ones, so it cannot undo a user's edit.
- Removing a duplicate deletes data on both sides, so the last copy can never be removed, and nothing is removed if a copy changed since it was listed.

## Design Constraints

- No CloudSync module may hold classifications again; a program that needs them asks the photo and file manager.
- The 9000 block of log event ids belonged to the removed module. Do not reuse it, so old logs stay unambiguous.

## Related Documents

- 07 Daemon and UI IPC contract: the file listing.
- 11 Solution structure and module boundaries.
