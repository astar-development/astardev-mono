# Wallhaven scraper app

Source: owner interviews 2026-12-04 and 2026-12-05, KB page
`decision-cloudsync-second-app-and-file-tools.md`, the owner's scraper config
export, and the old scraper at
`astar-dev-mono/apps/desktop/Scraper/AStarDev.WallpaperScraper/`. Status: Draft.
Date: 2026-12-05. Since then the scraper sends its tags to the photo and file manager
instead of CloudSync; the text below keeps the first plan.

## Problem

The owner's Wallhaven wallpaper scraper lives in the old `astar-dev-mono` repo
with its own file index, while CloudSync already indexes, hashes and syncs the
same Pictures folders. Keeping both means two indexes of hundreds of GB of
images, and Wallhaven tags cannot be used to find images in CloudSync. The
scraper has not run since the desktop rebuild.

## Goals

- Scrape Wallhaven again from this repo, with the old app's working features.
- Every downloaded wallpaper becomes searchable in CloudSync by its Wallhaven
  tags.
- No second index of files, sizes or hashes: CloudSync stays the system of
  record for files.

## Non-goals

- Subscriptions (never implemented in the old app).
- Browser login and every dead setting: login URL, username, email, password,
  headless, slow-motion delay, image pause, sub-directory name, page-range
  columns, the second API key column.
- Live image preview and Clear Downloads (later).
- Near-duplicate detection, and hash-based "already downloaded" checks.
- Migrating an old `astar-control.db` (none exists).
- Any direct read or write of the CloudSync SQLite database by the scraper.
- Plug-ins loaded into the Daemon.

## Current state

- Old scraper: Avalonia app on the Wallhaven JSON API with an API key
  (`X-API-Key`, sent to `/api/` paths only). Modes Hot, Top and Categories;
  categories are Wallhaven tag-id searches with resume progress. Own SQLite
  `ControlDb` with tag flags, downloaded and ignored wallpaper ids, file and
  image tables. Depends on the old repo's `[StrongType]` source generator and
  local copies of FunctionalParadigm, Utilities and logging packages.
  `ToFileExtension()` has no definition in that repo's source.
- CloudSync Daemon accepts any number of IPC clients on its Unix socket
  (`UnixSocketIpcServer`); a second app can reuse `AStarDev.CloudSync.IPC`. The
  socket path logic is internal to the UI (`DaemonSocketPath`).
- Classification links terms to files by `ItemId` only. There is no lookup from
  a local path to an item. `CreateCategory` rejects an existing name and
  `CreateTerm` returns no id; `CreateTerm` on an ignored term re-activates it as
  a User term (`ClassificationSuggestions.PromoteAsync`).
- Auto links are replaced on every classification run; User links are kept
  (`IFileClassificationStore`).
- A new local file gets an `ItemId` only after `LocalObserver` records it, and
  only inside a selected scope of a sync job.
- No IPC protocol version and no per-client authorisation.

## Requirements

Scraper app:

1. Must be a new Avalonia app `apps/desktop/AStarDev.WallhavenScraper` with
   `.TestsUnit` and `.TestsIntegration` projects in `AStarDev.slnx`.
1. Must reach CloudSync only through `AStarDev.CloudSync.IPC`; an architecture
   test must forbid references to Daemon, Persistence, SyncEngine,
   Classification and Domain, mirroring the UI rule.
1. Must keep its own small SQLite database under
   `~/.config/astardev-wallhaven-scraper/` holding only scraper data: settings,
   API key, search categories with progress, person categories, tag flags,
   downloaded wallpaper ids, ignored wallpaper ids and pending tag assignments.
   It must not store file sizes, hashes or image dimensions.
1. Must run Hot, Top and Categories modes, each selectable, in that order, with
   the old resume rules: categories resume at the page after the last complete
   page, restart at page 1 when Wallhaven's total or last page changed, and are
   skipped when complete and unchanged; Hot and Top always start at page 1.
1. Must keep the old API behaviour: at most 40 requests a minute, honour
   `Retry-After` on 429 with up to 3 retries, API key only on `/api/` requests,
   a 2-3 s random pause between pages and downloads, one run at a time, and
   cancel that saves completed pages.
1. Must skip a wallpaper whose id was downloaded or ignored before, even if the
   file was later moved or deleted.
1. Must not download a wallpaper with any tag flagged ignore, and must remember
   its id as ignored.
1. Must keep the old folder and file rules: famous root when any tag is famous;
   name and famous tags as a slugged folder segment; category slug as the last
   segment (`hot-wallpapers`, `top-wallpapers` for Hot and Top); file name
   `{famous tags}_{wallhavenId}{ext}` or `{wallhavenId}{ext}`; write to `.part`
   then rename.
1. Must decide "famous" for a new tag by the old rule (tag category in the
   person categories and name starting upper-case) unless the stored flag says
   otherwise.
1. Must provide the tag flag editor (ignore, is name, famous) and a settings
   editor for the working settings.
1. Must import the owner's legacy `scrapeConfiguration` JSON (search categories
   with progress, URLs, directories) and ignore its credential fields. Export
   must exclude the API key unless the user asks for it.
1. Must never log or display the API key.
1. Must warn on screen when a save root is not inside a CloudSync sync job's
   local root and selected scope, using `GetSyncJobs` and `GetSyncScopes`.
1. Must keep scraping when the Daemon is unreachable, queue each downloaded
   file's tags in its database, and send them when the Daemon is running. A
   queued entry is dropped when its file no longer exists on disk.
1. Must send every non-ignored tag of a wallpaper, with its Wallhaven tag
   category as the CloudSync category name.

Daemon and IPC:

1. Must add one IPC command that takes a batch of local paths, each with tags
   (text and category name), and attaches them; a batch must fit in the 1 MiB
   frame.
1. Must find or create each category by name and each term by text and category,
   ignoring case, without changing any existing term, and must create new terms
   with a new `TermSource.External`.
1. Must not attach, re-activate or recreate a term the user ignored.
1. Must create links that later classification runs do not remove.
1. Must report per path whether it was tagged, not yet known to the Daemon (the
   scraper retries), or outside every sync scope (the scraper drops it).
1. Must refuse the command in recovery mode.
1. Must update the public surface architecture test and architecture docs 07 and
   25.

Cross-cutting:

1. Must use FunctionalParadigm results for I/O, source-generated `LoggerMessage`
   logging, XML docs and `CancellationToken`s, per `CLAUDE.md`.
1. Must replace `[StrongType]` ids with plain records and take helpers from
   `nuget-packages/` instead of copying old packages.
1. Must localise UI strings in `en-GB` and `es-ES`.
1. Should run under the Aspire AppHost beside the Daemon and UI with the same
   `Ipc__SocketPath` and OTLP settings.

## Acceptance criteria

- Given a category with progress at page 12 of 12 and an unchanged total, when
  Categories runs, then no page is fetched for it.
- Given a changed total, when Categories runs, then it restarts at page 1.
- Given a 429 with `Retry-After: 5`, then the request is retried after 5 s.
- Given a wallpaper id already downloaded, then it is not fetched again.
- Given a tag flagged ignore, then nothing is downloaded and the id is
  remembered.
- Given a famous tag "Jane Doe" in category "Hot Wallpapers", then the file is
  `{famous root}/jane-doe/hot-wallpapers/Jane_Doe_{id}.jpg`.
- Given the owner's JSON, when imported, then its categories and progress appear
  and no credential is stored.
- Given the Daemon stopped, when a wallpaper downloads, then its tags are
  queued; when the Daemon starts and records the file, then the tags appear on
  it in CloudSync search.
- Given an ignored term "beach", when the scraper sends "beach", then the term
  stays ignored and no link is made.
- Given a user-edited term, when the scraper sends the same text, then the term
  is unchanged and linked.
- Given a reclassify run, then scraper links remain.
- Given recovery mode, then the tag command is refused.
- Architecture tests fail if the scraper references any CloudSync assembly other
  than IPC.

## Constraints and decisions

- 2026-12-04: own app over IPC; the Daemon is the only CloudSync database owner;
  scraper keeps a small database of scraper-only data; Wallhaven tag categories
  create CloudSync categories without overwriting edited terms; no old database
  to migrate.
- 2026-12-05: port working features only; all non-ignored tags become terms
  under their Wallhaven category; scrape without the Daemon and tag later.
- 2026-12-05: scraper-created terms carry a new `TermSource.External`, so seed
  and suggestion logic never touch them and the terms screen can show their
  origin. A save root outside every sync scope warns but does not block.
- Wallhaven access is the JSON API with an API key, not a browser login.

## Risks

- The Daemon has no client authorisation or protocol version: a scraper bug
  could send any command, and a renamed IPC record breaks the scraper silently.
  Keep the scraper's IPC use to a few named messages, covered by tests.
- Tens of thousands of Wallhaven tags will add many CloudSync terms; the terms
  screen pages at 500.
- A file outside every sync scope never gets an `ItemId`, so its tags are
  dropped.
