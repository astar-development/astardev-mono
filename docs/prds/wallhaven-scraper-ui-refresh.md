# Wallhaven scraper UI refresh

Source: owner interview 2026-12-13. Builds on
[wallhaven-scraper.md](wallhaven-scraper.md). Status: Draft. Date: 2026-12-13.

## Problem

The scraper works, but its window is mostly a settings form: five expanders,
Run/Cancel at the top, one line of status text and a single 320px thumbnail of
the last save. The owner opens the app to watch runs, and the screen gives
little to watch: no history of what arrived, no counts beyond downloads, and no
sign when a run is held by Wallhaven's rate limit.

## Goals

- Watching a run is the main screen: a live gallery of recent saves, run
  counters and rate-limit state.
- The window looks alive: the latest wallpaper, blurred, fills the background
  and sets the accent colour.
- Navigation matches CloudSync: a left rail with Run, Categories, Tags and
  Settings pages.

## Non-goals

- No lightbox, delete, reject or browse-all-on-disk: curation belongs to Photo
  Manager.
- No web UI; the app stays Avalonia.
- No per-category progress bars on the Run page (the Categories page keeps its
  existing progress text).
- No CloudSync-style theme switching.
- No change to scraping, pacing, rate limits or what is downloaded.

## Current state

- `Application/MainWindow.axaml` hosts the Run/Cancel bar, a "show thumbnail"
  `ToggleSwitch` (toggled by the `T` key in `MainWindow.axaml.cs`), the
  CloudSync save-root warning and `Settings/Views/SettingsView.axaml` (site,
  modes, directories, categories, person categories, famous people).
- `Scraping/ScrapeViewModel.cs` holds `Status`, one `Thumbnail` and disposes the
  previous image on each save.
- `Scraping/ThumbnailLoader.cs` decodes at a fixed `Width = 320`.
- `Scraping/CategoryScrape.cs`: `ScrapeProgress(Category, Page, LastPage,
  Downloaded, SavedFile)` and `ScrapeSummary(Downloaded, FailedCategories)`.
  There is no skipped, ignored or per-wallpaper failed count.
- `Scraping/WallpaperIngestion.cs` skips known ids, marks tag-ignored wallpapers
  and logs per-wallpaper failures, but does not report them upward.
- `Scraping/WallhavenRateLimitingHandler.cs` waits on a sliding-window limiter
  (40/minute) and on 429 `Retry-After` delays; neither is visible to the UI.
- The tag editor is a modal `TagFlags/Views/TagFlagEditorWindow.axaml`, reloaded
  on every open.
- Settings live in the SQLite DB at `~/.config/astardev-wallhaven-scraper/` and
  travel with Export/Import.
- CloudSync's rail (`AStarDev.CloudSync.UI` `MainWindow.axaml`) is a 64px
  `ListBox` of emoji glyphs over `DestinationViewModel` in CloudSync
  Presentation. The scraper references only CloudSync IPC, so it builds its own
  small rail rather than taking that dependency.
- Strings are localised in `Localisation/Strings/{en-GB,es-ES}/*.json`.

## Requirements

1. Must: the main window shows a left navigation rail (64px, emoji glyphs,
   tooltip and accessible name per entry) with Run, Categories, Tags and
   Settings; Run is selected on start.
1. Must: the Run page shows Run and Cancel, the CloudSync save-root warning, the
   mode pills, the counters, the rate-limit indicator and the gallery.
1. Must: Hot, Top and Categories are toggle pills on the Run page, bound to the
   same `RunHot`/`RunTop`/`RunCategories` values the checkboxes use today, with
   the same save-on-run behaviour.
1. Must: the Run page shows Downloaded, Skipped (already known), Ignored
   (blocked by a tag flag) and Failed (per wallpaper) counts for the current
   run, updated live and reset when a run starts.
1. Must: while a request waits on a 429 back-off, the Run page shows a countdown
   in seconds to the retry; it disappears when the retry is sent.
1. Must: while an API request waits in the app's own limiter queue, the Run page
   shows a "waiting for rate limit" badge with no timer.
1. Must: the gallery shows the last 50 wallpapers saved this run, newest first;
   the 51st save drops and disposes the oldest image.
1. Must: a new tile fades and scales in; a new run clears the gallery.
1. Must: a slider sets the gallery tile width from 120px to 600px; tiles keep
   each image's aspect ratio.
1. Must: thumbnails are decoded wide enough to stay sharp at the largest tile
   size, not at a fixed 320px.
1. Must: the slider position is saved to a UI preferences file in the scraper's
   settings folder, restored on start, and not included in configuration
   Export/Import.
1. Must: the latest saved wallpaper fills the window background, blurred and
   darkened so text stays readable, and cross-fades on each save.
1. Must: the accent colour (buttons, pills, slider, progress) is derived from
   the latest wallpaper and returns to the theme default when no run image is
   shown.
1. Should: the accent change is isolated so it can be reverted in one place.
1. Must: the `T` key toggles the gallery and backdrop, as it toggles the
   thumbnail today, and is ignored while typing in a text box.
1. Must: the Categories page holds the search category list, add and remove,
   moved from the settings form.
1. Must: the Tags page holds the tag flag editor (filter, rows, save), which
   reloads each time the page is shown; the modal window is removed.
1. Must: the Settings page holds site, directories, person categories, famous
   people, Save, Import, Export and the API-key export option.
1. Must: every new string has keys in both `en-GB` and `es-ES`.
1. Must: new logic (counters, gallery cap, countdown, preferences, accent
   colour) has unit tests written first.

## Acceptance criteria

- Given the app starts, then the rail shows four entries and the Run page is
  visible.
- Given Hot and Categories pills are on, when Run is pressed, then the saved
  configuration has `RunHot` and `RunCategories` true and `RunTop` false.
- Given a page with 2 known ids, 1 tag-ignored, 1 failing and 3 new wallpapers,
  when it is ingested, then the counters read Skipped 2, Ignored 1, Failed 1,
  Downloaded 3.
- Given a 429 with `Retry-After: 30`, then the countdown starts at 30 and
  reaches 0 as the fake time provider advances, then hides.
- Given the limiter has no permit, then the queued badge shows until the permit
  is granted.
- Given 60 saves in one run, then the gallery holds the newest 50 and the 10
  older images were disposed.
- Given the slider is set to 400 and the app restarts, then the slider reads 400
  and an exported configuration has no tile size.
- Given the preferences file is missing or corrupt, then the slider uses its
  default and the app starts.
- Given a mostly red wallpaper is saved, then the accent is a red hue; given a
  new run starts, then the accent is the theme default.
- Given the Tags page is opened after a scrape stored new tags, then those tags
  are listed.
- Given every localisation file, then each key in `en-GB` exists in `es-ES`.

## Constraints and decisions

Interview 2026-12-13:

- The scraper is for watching runs; Photo and File Manager does management.
- Gallery holds the last 50 saves of the current run; the owner suggested 25-50.
- Blurred backdrop: yes. Nav rail: yes, like CloudSync. Lightbox: no.
- Run page: mode pills, counters and the rate-limit countdown; no per-category
  bars.
- Slider position is remembered, in a local UI prefs file, not the DB.
- Tag editor moves to the Tags page.
- Accent follows the wallpaper; revert if the owner dislikes it.
- Countdown is exact for 429 back-offs; limiter queue waits show a badge only.
- Counters split Downloaded, Skipped, Ignored and Failed (per wallpaper).
- Stays Avalonia (12.2.1); use its built-in blur effect and transitions, no new
  packages.

Code constraints: `LoggerMessage` logging, `Result` types across I/O, XML docs
on public members, `CancellationToken` on async methods, file-scoped namespaces,
max line 300 characters.

## Risks

- Memory: 50 decoded images at 600px plus a full-window backdrop. Decode the
  backdrop small (blur hides detail) and dispose every dropped image.
- Blur cost: a large blur radius on a full-window image can be slow on software
  rendering; blur a small decoded copy scaled up.
