# Proposal

## Why

OpenSpec covers CloudSync only.
The photo manager (`apps/desktop/AStarDev.PhotoManager`) and the Wallhaven scraper (`apps/desktop/AStarDev.WallhavenScraper`) have grown well past their PRDs and epics, and their behaviour lives only in code, XML doc comments and tests.
This change seeds their specs the same way `seed-sync-core` and `seed-ux` seeded CloudSync's: the specs describe the code as built.

## What Changes

- Seed one spec per capability of each app under two new domains, `photo-manager/` and `wallhaven-scraper/`.
- Specify behaviour users and other programs rely on (what is shown, when, what an action does, what is sent to CloudSync, what happens on failure), not layout, wording or look.
- Each requirement describes behaviour as built; where `docs/prds/wallhaven-scraper.md`, `docs/prds/wallhaven-scraper-ui-refresh.md` or epic #622 and the code disagree, the code wins and the difference is listed in `design.md`.
- Intent from a PRD that was never built is left out.
- The CloudSync side of the IPC both apps use (`ListImageFiles`, `GetFileStatistics`, `TagFilesByPath`, `UntagFilesByPath`, `GetFileTagging`) stays in `cloudsync/file-statistics` and `cloudsync/file-classification`; these specs only say how each app uses it.
- No application code changes.

## Capabilities

### New Capabilities

Wallhaven scraper:

- `wallhaven-scraper/scrape-runs`: the Hot, Top and Categories modes, their order, resume and skip rules, one run at a time, cancel, counts and status.
- `wallhaven-scraper/wallhaven-api`: how the scraper talks to Wallhaven: the API key header, the rate limit, 429 retries, timeouts, pacing and JSON-only responses.
- `wallhaven-scraper/wallpaper-ingestion`: known and ignored wallpaper ids, tag flags for new tags, the ignore rule, and the folder and file naming rules.
- `wallhaven-scraper/cloudsync-tagging`: queueing each download's tags, sending them to the CloudSync daemon over IPC, and warning about save folders outside every sync scope.
- `wallhaven-scraper/configuration`: the scraper's own database, the settings editor, defaults, legacy import, export and API key secrecy.
- `wallhaven-scraper/tag-flags`: the tag flag editor.
- `wallhaven-scraper/app-shell`: the window, navigation, gallery, backdrop and accent, tray, single instance, UI preferences, localisation and telemetry.

Photo manager:

- `photo-manager/app-shell`: navigation groups and tabs, opening on the memories, tray, single instance, themes, localisation, telemetry and the CloudSync link status.
- `photo-manager/statistics-dashboard`: the file statistics dashboard and its charts.
- `photo-manager/photo-index`: the photo manager's own database, its sync from the daemon, and the background processing stages (metadata, perceptual hash) with progress and pause.
- `photo-manager/photo-browsing`: the photo grid, the shared viewer and slideshow, thumbnails, favourites and "never show" marks.
- `photo-manager/timeline`: the timeline by date taken, undated photos and date overrides.
- `photo-manager/map`: the map of photos by GPS position.
- `photo-manager/photo-search`: photo search through CloudSync's file search.
- `photo-manager/duplicate-review`: exact copies, similar photos and bursts, keeper rules, decisions and the removal list.
- `photo-manager/cleanup-review`: screenshots, blurry or badly exposed shots and large videos.
- `photo-manager/storage-report`: per-account space that removing duplicates and clutter would save.
- `photo-manager/events-and-trips`: grouping photos into events and trips, home, and the user's corrections.
- `photo-manager/albums-and-export`: smart albums, export to a folder or zip, and sharing by email.
- `photo-manager/people`: faces, grouping them into people, the people screen and people tags sent to CloudSync.
- `photo-manager/ai-tagging`: the AI models, CLIP embeddings, scoring photos against CloudSync terms, the tag review and the threshold.
- `photo-manager/places`: naming where a photo was taken offline and sending places to CloudSync.
- `photo-manager/memories`: the day's memories, how photos are picked, and the daily notification.
- `photo-manager/wallpaper`: the rotating desktop wallpaper.
- `photo-manager/background-schedule`: the headless verbs and the systemd user timers that run them while the app is closed.
- `photo-manager/videos`: reading video details and video thumbnails.

### Modified Capabilities

None.

## Impact

- New specs under `openspec/specs/photo-manager/` and `openspec/specs/wallhaven-scraper/` when the change is archived.
- `docs/prds/wallhaven-scraper*.md` stay as the history of intent; the specs become the source of truth for the two apps' behaviour.
