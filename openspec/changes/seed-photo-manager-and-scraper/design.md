# Design

## Context

See proposal.md - Why.
`AStarDev.WallhavenScraper` (Scraping, CloudSync, Configuration, Database, Settings, TagFlags, Application, Tray) and `AStarDev.PhotoManager` (every feature folder) were read, mostly through their XML doc comments and constants, with spot checks of the code where a doc comment left a rule open.
They were compared with `docs/prds/wallhaven-scraper.md`, `docs/prds/wallhaven-scraper-ui-refresh.md`, epic #622 and `docs/runbooks/photomanager-schedule.md`.
Same rule as the CloudSync seeds: the specs describe the code as built, and each disagreement is listed under Conflicts for Review.

## Goals / Non-Goals

**Goals:**
- Every SHALL in the 26 new specs is true of the code today.
- Every PRD/code disagreement found is listed for a per-item decision.

**Non-Goals:**
- Fixing any conflict found.
- Layout, wording, colours, glyphs and animation: covered by view tests, not specs.
- The daemon's side of the IPC both apps use; it stays in `cloudsync/file-statistics` and `cloudsync/file-classification`.
- Internal design such as the stage worker pipeline, EF Core, ONNX Runtime or SkiaSharp, except where a user can see the effect (a configuration key, a folder, a program run).

## Decisions

### Two new domains, one spec per capability
The specs go under `photo-manager/` and `wallhaven-scraper/`, mirroring `cloudsync/`.
Capabilities follow the apps' feature folders and screens, so a change to one screen touches one spec.

### Configuration keys, folders and programs are behaviour
Keys such as `PhotoIndex:SyncInterval`, data folders such as `$XDG_DATA_HOME/astardev-photomanager/`, and programs run such as `systemctl`, `gsettings`, `qdbus-qt6`, `notify-send`, `ffprobe` and `xdg-email` are named, because users and the runbook rely on them.

### Defaults are specified, tuning constants only where users meet them
Thresholds the user sees or sets (clean-up thresholds, AI tag threshold, wallpaper interval) and limits that shape behaviour (40 requests a minute, 7-day category skip) are specified.
Model calibration constants (face similarity 0.45 and 0.4, CLIP floor 0.2 and minimum similarity 0.22) are specified because they decide which tags and people users see; changing one is a behaviour change.

## Conflicts for Review

Wallhaven scraper:

- **W1 Famous rule.** PRD: a new tag is famous when its category is a person category and its name starts upper-case. Code: that makes it a *name*; it is famous only when the name is also in the famous people list (`TagFlagRules`, `FamousPeopleDefaults`). Spec follows the code.
- **W2 Default modes.** PRD: Hot, Top and Categories each selectable. Code: Hot and Top are off by default so an existing setup keeps running Categories only (`ScraperSettings`). Spec follows the code.
- **W3 Seven-day skip.** Not in the PRD. Code: a category finished, or found complete and unchanged, is skipped without a request for seven days (`CategoryScrape`).
- **W4 Complete and unchanged.** PRD acceptance: "no page is fetched". Code: the first page is fetched to compare totals, and no wallpaper is fetched. Spec says no wallpaper is fetched.
- **W5 Rate limit scope.** PRD: at most 40 requests a minute. Code: the limit covers `/api/` requests only; image downloads are paced 2-3 s but take no permit (`WallhavenRateLimitingHandler`).
- **W6 Hot list query.** PRD: Hot mode. Code: Hot is a fixed search of people at every purity without AI art (`HotAndTopScrape.HotSearch`), not editable.
- **W7 Gallery size.** UI refresh PRD: last 50 saves. Code: 16 (`ScrapeViewModel.GalleryCapacity`), across 4 columns. Spec follows the code.
- **W8 Tag sending cadence.** PRD: send when the daemon is running. Code: tries on start and every 30 s, dropping queued files no longer on disk first.

Photo manager:

- **P1 Similarity thresholds.** Code reads `Similarity:*` settings from the photo index but no screen sets them. Spec says so; a settings control is a possible follow-up.
- **P2 Stale doc comment.** `AddPhotoManager`'s XML comment says the wallpaper is set through `gsettings` only; the code also sets it on KDE Plasma through `qdbus-qt6` (`DesktopBackground`). Spec follows the code; the comment should be corrected.
- **P3 Epic #622 scope.** The epic covers the dashboard only and lists browsing, thumbnails, search and duplicate review as later; all of those, and much more, are built. No conflict in behaviour; the specs cover what is built.

## Risks / Trade-offs

- [Specs read mostly from doc comments] A doc comment that drifted from its code would carry into a spec. Mitigation: task 2 maps every scenario to a test and corrects any the tests contradict.
- [Large surface] 26 specs make review long. Mitigation: each spec is short and follows one screen or worker.
