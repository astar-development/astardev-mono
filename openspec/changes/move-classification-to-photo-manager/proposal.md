# Proposal

## Why

CloudSync classifies, tags, searches and counts files as well as syncing them, and the photo manager now covers that ground for the user.
CloudSync should only sync accounts, but the photo manager and the Wallhaven scraper both store and read their tags through its daemon, so the features must move before they can be removed.

## What Changes

- The photo manager owns classification: categories, terms, the shipped seed, the classification engine, suggestions, reclassify, vocabulary export and import, and every file's tags, in its own database.
- The photo manager gains a Classifications screen, search by size, modified date and chosen order, and its own search and statistics that work while CloudSync is stopped.
- The photo manager indexes every synced file, not only photos and videos, for search, tags, statistics and exact duplicates. Photo screens still show photos and videos only.
- The photo manager can move chosen exact duplicates to the desktop trash after confirmation. CloudSync then deletes them from the cloud as for any local deletion.
- The photo manager accepts tags from other programs, and the Wallhaven scraper sends its tags there.
- Existing terms and user tags are copied from CloudSync once, before anything is dropped.
- **BREAKING** CloudSync loses the Classifications and Search screens on desktop and web, duplicate removal, thumbnails, file statistics, and the IPC requests behind them.
- **BREAKING** CloudSync's file listing no longer carries terms, categories or places, and can list every file.
- **BREAKING** CloudSync's database drops its classification tables, in a last step the owner approves after checking the copied tags.

Out of scope: a browser version of the photo manager, deleting similar or burst photos, and deleting files that are stored only online.

## Capabilities

### New Capabilities

- `photo-manager/file-index`: which CloudSync files the photo manager indexes and what each screen shows of them.
- `photo-manager/classification`: categories, terms, seed, engine, reclassify, suggestions, export and import, the Classifications screen, and the one-time copy from CloudSync.
- `photo-manager/tagging`: tags from other programs and from the photo manager's own places, people and AI tags.
- `photo-manager/file-search`: finding indexed files by name, term, size, date, account and type.
- `photo-manager/file-statistics`: the counts on the dashboard.
- `photo-manager/duplicate-removal`: moving chosen exact duplicates to the trash.

### Modified Capabilities

- `cloudsync/file-classification`: every requirement removed.
- `cloudsync/file-search`: every requirement removed.
- `cloudsync/file-statistics`: statistics removed; the file listing loses terms and gains every other file.
- `cloudsync/navigation-and-shell`: eight primary destinations instead of ten.
- `cloudsync/web-client`: thumbnails and import upload removed.
- `cloudsync/daemon-startup`: no classification step or seed.
- `cloudsync/error-recovery`: recovery mode no longer mentions classification or tagging.

## Impact

- `AStarDev.PhotoManager`: new classification, search, statistics and tag server code, a Classifications screen, and `photos.db` migrations. About 1.07 million user tags are copied and about 3.3 million automatic ones recomputed.
- New `AStarDev.PhotoManager.Contracts` project with the tagging messages, used by the photo manager and the scraper.
- `AStarDev.WallhavenScraper`: sends to the photo manager's socket; its queue keeps tags while the photo manager is closed.
- CloudSync: the `Classification` project and its tests are deleted, with the related code in IPC, Ports, Persistence, Daemon, Presentation, UI and Web, and a migration that drops tables and triggers.
- Aspire AppHost (a second socket), architecture tests, architecture docs and the website's error catalogue.
