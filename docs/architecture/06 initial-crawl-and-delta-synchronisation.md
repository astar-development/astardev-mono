# 6 Initial Crawl and Delta Synchronisation

> **Behaviour lives in the spec.**
> Which folders a job covers is specified in [`cloudsync/sync-scopes`](../../openspec/specs/cloudsync/sync-scopes/spec.md).
> The crawl, delta processing, token recovery, remote deletes and remote folder renames are specified in [`cloudsync/crawl-and-delta`](../../openspec/specs/cloudsync/crawl-and-delta/spec.md).
> Bootstrap modes are specified in [`cloudsync/reconciliation`](../../openspec/specs/cloudsync/reconciliation/spec.md).
> This document keeps the reasoning behind them.
> Where they disagree, the spec wins.

---

## Why Selective Sync Is a Core Feature

CloudSync does not assume a whole OneDrive should be on the disk.
A large drive can hold far more than the local disk, or content the user never wants locally (videos, photo archives).
So nothing is synchronised until the user chooses folders, and a connected account is not a synchronising one.

## Why the Most Specific Scope Wins

Users think in "this folder, except that one, except this bit inside it".
Letting the longest matching path decide supports that nesting without a special rule for each level.

## Why Deselecting Never Deletes

Deselecting a folder means "stop syncing it", not "remove it from my disk".
Deleting local files on deselection would destroy data the user may have no other copy of.
Pending work inside the deselected folder is dropped, though, so a change of mind takes effect at once instead of finishing queued uploads.

## Why Delta Mode Is the Normal Mode

A full crawl of hundreds of thousands of items is slow and costly for the provider.
After the first crawl, the provider's change feed reports only what changed, so steady-state sync costs little.
The aim of the crawl is to establish knowledge of the scope and get into delta mode as soon as possible, not to download content.

## Why Metadata First

The crawl records identity, path, size, modified time, ETag and parent, and downloads nothing.
That makes CloudSync usable while a large crawl is still running, and leaves room for Files On-Demand later (online-only, cached and always-available states), which is post-MVP.

## Why the Crawl Is Resumable

A crawl of a large drive can take a long time, and a restart must not start it again from zero.
Each page is stored with its checkpoint in one write, so the crawl continues from the last stored page and never holds more than one page in memory.

## Why a Spent Token Reindexes Only Its Scope

A provider can expire a delta token at any time.
Listing that one scope again recovers without touching the others and without an application reset.

## Why Remote Deletes Keep Files Still on Disk

Planning follows delta processing directly, and a remote delete raises no local event.
Keeping the deleted file's local observation lets the planner decide without a rescan: an unchanged file is deleted locally, a changed one becomes a conflict.
Dropping the row instead would make the item look gone on both sides, forget its baseline, and later upload the file again.
A file never synchronised has no baseline, so it is never deleted.

## Why Folders Are Removed Only When Empty

Removing a folder recursively could delete an untracked or hidden file the user put there.
Removing only empty folders, one at a time, after all work below them is finished, deletes nothing but the folder itself.

## Why a Remote Folder Rename Moves the Local Folder

A provider reports a renamed folder alone, without its descendants.
Treating each descendant as deleted and recreated would download the whole subtree again; moving the local folder once keeps everything in place.
The job waits while the move is owed, so no operation runs against paths that are about to change.
