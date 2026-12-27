# 25 File Classification

> **Behaviour lives in the specs.**
> Categories, terms and links, the seed, classifying files as they sync, suggestions, tagging by path, reclassify, export and import and the Classifications screen are specified in
> [`cloudsync/file-classification`](../../openspec/specs/cloudsync/file-classification/spec.md).
> The Search screen and duplicate removal are in [`cloudsync/file-search`](../../openspec/specs/cloudsync/file-search/spec.md).
> This document keeps the reasoning and the design constraints behind them.
> Where they disagree, the specs win.

## Purpose

Synced files carry meaning in their extension, folders and path words.
Classification links each file to terms, and each term to a category, so the user can browse and group files without reading paths.

## Non-Goals

- Content-based classification.
- A second database file.
- Any change to reconciliation or sync decisions.

## Why Classification Never Affects Sync

Classification is a view over synced files, not a sync input.
So it runs after an index write, a failure is only logged, and nothing in reconciliation reads it.

## Why Links Key on the Item

A path changes on every rename or move; the item identity does not.
Keying links on the item keeps a user's choices through renames, and deleting the item removes its links with it.

## Why the User's Choices Always Win

Automatic links are recomputed freely, so they must never overwrite what the user chose.
User links survive a reclassify, ignored terms are kept rather than deleted so they never return, and a newer seed never restores a term the user ignored or edited.
Links made by another program through `TagFilesByPath` are user links for the same reason.

## Why Another Program Only Adds Terms

Other programs can tag files by local path; the wallpaper scraper sends its tags to the photo manager instead.
They may add missing categories and terms but never change existing ones, so an outside program cannot undo a user's edit or re-activate an ignored term.

## Why Reclassify Yields to Sync

SQLite allows one writer.
A whole-index reclassify works a page at a time and pauses between pages so sync writes are never starved, and it is safe to cancel and rerun.
It starts in the background after startup so a long run never delays the daemon accepting connections.

## Why Duplicate Removal Is Guarded

Removing a copy deletes data on both sides.
So the last copy can never be removed, nothing is removed if any copy changed since it was listed, local copies go to the trash first, and every removal is audited.

## Design Constraints

These are enforced by tests rather than specified as behaviour:

- `AStarDev.CloudSync.Classification` depends only on Domain, Ports, Errors and FunctionalParadigm; only the Daemon references it, and Persistence implements its ports.
- Classification tables live in the one `CloudSyncDbContext` and SQLite file; bulk writes are batched, and a second file is reconsidered only if sync stalls during a reclassify are measured.
- Classification log messages use the 9000 block of event ids, in a `ClassificationLog` class.

## Related Documents

- 07 Daemon and UI IPC contract: classification commands and views.
- 11 Solution structure and module boundaries.
- 14 Solution startup and composition: where the seed and reclassify start.
- 15 Architecture testing and governance.
