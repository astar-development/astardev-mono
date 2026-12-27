# Wallhaven scraper UI refresh: slices

PRD: [wallhaven-scraper-ui-refresh.md](wallhaven-scraper-ui-refresh.md). Status:
Draft plan. Date: 2026-12-13.

## Epic

Title: Wallhaven scraper UI refresh.

Summary: turn the scraper's settings-form window into a screen worth watching. A
CloudSync-style navigation rail splits it into Run, Categories, Tags and
Settings pages; the Run page shows mode pills, run counters, rate-limit state
and a live gallery of the last 50 saves; the latest wallpaper, blurred, fills
the background and sets the accent colour.

Goals: see the PRD Goals. Out of scope: lightbox and curation (Photo and File Manager),
web UI, per-category bars on the Run page, theme switching, any change to what
is scraped.

Definition of done: every slice merged, every epic acceptance item ticked with
evidence.

## Order

| Wave | Slice | Blocked by | Parallel with | Est. files |
|------|-------|------------|---------------|------------|
| 1 | S1 #751 Rail and pages | none | none | 22 |
| 2 | S2 #752 Run counters | S1 | S3, S4 | 14 |
| 2 | S3 #753 Rate-limit indicator | S1 | S2, S4 | 14 |
| 2 | S4 #754 Live gallery and slider | S1 | S2, S3 | 18 |
| 3 | S5 #755 Backdrop and accent | S4 | none | 12 |

Critical path: S1 then S4 then S5.

Wave 2 hotspots: `Scraping/ScrapeViewModel.cs`, the Run page XAML,
`Localisation/ScrapeText.cs` and both `Scrape.json` files. Expect small merge
conflicts; whoever merges second rebases on main.

Paths below are relative to
`apps/desktop/AStarDev.WallhavenScraper/AStarDev.WallhavenScraper` (app) and
`.../AStarDev.WallhavenScraper.TestsUnit` (tests). Run one test class with:

```bash
dotnet test --project apps/desktop/AStarDev.WallhavenScraper/AStarDev.WallhavenScraper.TestsUnit/AStarDev.WallhavenScraper.TestsUnit.csproj --filter-class "<Namespace.ClassName>"
```

Gate for every slice:

```bash
dotnet build
dotnet test --solution AStarDev.slnx --filter-not-namespace "*Integration*"
```

## Slices

### S1 (#751): Navigation rail and pages

Goal: the window becomes a 64px emoji rail plus Run, Categories, Tags and
Settings pages; Hot/Top/Categories become pills on the Run page; the tag editor
becomes the Tags page.

PRD requirements: 1, 2 (layout; counters, indicator and gallery added by S2 to
S4), 3, 16, 17, 18, 19, 20.

Scope in: a small rail view model in the scraper (not CloudSync Presentation's
`DestinationViewModel`); `MainWindow.axaml`, `MainWindow.axaml.cs`,
`MainWindowViewModel.cs`; new Run, Categories and Tags views; trimmed
`SettingsView.axaml`; delete `TagFlagEditorWindow`; pills bound to
`SettingsViewModel.RunHot/RunTop/RunCategories`; the existing thumbnail and `T`
shortcut keep working on the Run page; new strings in `en-GB` and `es-ES`. Scope
out: counters, rate-limit indicator, gallery, backdrop.

Acceptance criteria:

- Given the app starts, then the rail shows four entries and the Run page is
  visible.
- Given Hot and Categories pills are on, when Run is pressed, then the saved
  configuration has `RunHot` and `RunCategories` true and `RunTop` false.
- Given the Tags page is opened after a scrape stored new tags, then those tags
  are listed.
- Given every localisation file, then each key in `en-GB` exists in `es-ES`.

Main files: `Application/MainWindow*.cs/.axaml`,
`Application/MainWindowViewModel.cs`, new `Application/Navigation*.cs`, new
`Scraping/Views/RunView.axaml(.cs)`, new `Settings/Views/CategoriesView.axaml
(.cs)`, new `TagFlags/Views/TagsView.axaml(.cs)`, `SettingsView.axaml`,
`Composition/ScraperServiceCollectionExtensions.cs`, `Localisation/*Text.cs`,
four JSON files, tests.

Conflict hotspots: none (wave 1 alone).

Verification:

| Criterion | Check |
|-----------|-------|
| Rail, four entries, Run first | Test: `MainWindowViewModelShould.ListFourDestinationsWithRunSelected` |
| Pills save modes | Test: `ScrapeViewModelShould.SaveTheModesTurnedOnByThePills` |
| Tags reload on show | Test: `MainWindowViewModelShould.ReloadTheTagsWhenTheTagsPageIsShown` |
| Locale parity | Test: existing `LocalisationShould` |
| Pages look right | Manual, below |
| Build, tests, lint | Gate |

Manual (needs a person): 1. `dotnet run --project
apps/desktop/AStarDev.WallhavenScraper/AStarDev.WallhavenScraper`. 1. Click each
rail entry; expect Run, Categories, Tags, Settings pages with their old
controls. 1. Toggle pills, run, cancel; expect Settings unchanged elsewhere.

Tests to write first: the three named tests above.

Definition of done:

- [ ] Build and unit tests pass (gate commands).
- [ ] Listed checks pass; manual steps done.
- [ ] Markdown and line-length lint clean.
- [ ] No unrelated files changed.
- [ ] PRD requirements 1, 3, 16 to 20 covered.
- [ ] PR description reports evidence (command output, test counts).

### S2 (#752): Run counters

Goal: Downloaded, Skipped (already known), Ignored (tag flag) and Failed (per
wallpaper) counts show live on the Run page.

PRD requirements: 4.

Scope in: extend `ScrapeProgress` and `ScrapeSummary` in
`Scraping/CategoryScrape.cs`; report counts from `WallpaperIngestion`,
`CategoryScrape`, `HotAndTopScrape`; sum them in `SearchOrchestrator`;
properties in `ScrapeViewModel`, reset on run; counter row on the Run view;
strings. Scope out: rate limit, gallery.

Acceptance criteria:

- Given a page with 2 known ids, 1 tag-ignored, 1 failing and 3 new wallpapers,
  when it is ingested, then the counters read Skipped 2, Ignored 1, Failed 1,
  Downloaded 3.

Main files: `Scraping/WallpaperIngestion.cs`, `CategoryScrape.cs`,
`HotAndTopScrape.cs`, `SearchOrchestrator.cs`, `ScrapeViewModel.cs`, Run view,
`ScrapeText.cs`, two `Scrape.json`, matching `*Should.cs` tests.

Conflict hotspots: wave 2 files listed under Order.

Verification:

| Criterion | Check |
|-----------|-------|
| Page counts | Test: `WallpaperIngestionShould.CountKnownIgnoredFailedAndDownloadedWallpapers` |
| Modes summed | Test: `SearchOrchestratorShould.AddTheCountsOfEveryMode` |
| Reset on run | Test: `ScrapeViewModelShould.ResetTheCountersWhenARunStarts` |
| Counters visible | Manual: run a scrape; expect four counters rising |
| Build, tests, lint | Gate |

Tests to write first: the three named tests above.

Definition of done: as S1, with PRD requirement 4 covered.

### S3 (#753): Rate-limit indicator

Goal: the Run page counts down a 429 back-off and shows a "waiting for rate
limit" badge while queued in the app's limiter.

PRD requirements: 5, 6.

Scope in: a singleton rate-limit status (retry time, queued flag) written by
`WallhavenRateLimitingHandler` around the limiter wait and the 429 delay;
`ScrapeViewModel` ticks a countdown from `TimeProvider`; badge and countdown on
the Run view; DI registration; strings. Scope out: estimating queue waits.

Acceptance criteria:

- Given a 429 with `Retry-After: 30`, then the countdown starts at 30 and
  reaches 0 as the fake time provider advances, then hides.
- Given the limiter has no permit, then the queued badge shows until the permit
  is granted.

Main files: `Scraping/WallhavenRateLimitingHandler.cs`, new
`Scraping/RateLimitStatus.cs`, `ScrapeViewModel.cs`, Run view,
`ScraperServiceCollectionExtensions.cs`, `ScrapeText.cs`, two `Scrape.json`,
tests.

Conflict hotspots: wave 2 files listed under Order, plus DI registration (shared
with S4).

Verification:

| Criterion | Check |
|-----------|-------|
| 429 retry time | Test: `WallhavenRateLimitingHandlerShould.ReportTheRetryTimeWhileBackingOff` |
| Countdown to zero | Test: `ScrapeViewModelShould.CountDownToTheRetryThenHide` |
| Queued badge | Test: `WallhavenRateLimitingHandlerShould.ReportQueuedWhileWaitingForAPermit` |
| Visible in app | Manual: Hot+Top+Categories run without API key until queued; expect badge |
| Build, tests, lint | Gate |

Tests to write first: the three named tests above.

Definition of done: as S1, with PRD requirements 5 and 6 covered.

### S4 (#754): Live gallery and tile-size slider

Goal: the single thumbnail becomes a gallery of the last 50 saves, newest first,
fading in, sized by a remembered slider.

PRD requirements: 7, 8, 9, 10, 11, 15 (gallery part).

Scope in: `ThumbnailLoader` decodes at the largest tile width (600);
`ScrapeViewModel` holds a capped collection, disposes dropped images, clears on
run; Run view wrap layout with fade/scale transition and slider (120 to 600);
new UI preferences file (JSON beside the DB in
`~/.config/astardev-wallhaven-scraper/`) read on start and written on change,
tolerant of missing or corrupt files; `T` toggles the gallery; strings. Scope
out: backdrop, accent.

Acceptance criteria:

- Given 60 saves in one run, then the gallery holds the newest 50 and the 10
  older images were disposed.
- Given the slider is set to 400 and the app restarts, then the slider reads 400
  and an exported configuration has no tile size.
- Given the preferences file is missing or corrupt, then the slider uses its
  default and the app starts.

Main files: `Scraping/ThumbnailLoader.cs`, `ScrapeViewModel.cs`, Run view, new
`Application/UiPreferences.cs`, `MainWindow.axaml.cs`,
`ScraperServiceCollectionExtensions.cs`, `ScrapeText.cs`, two `Scrape.json`,
tests.

Conflict hotspots: wave 2 files listed under Order, plus DI registration (shared
with S3).

Verification:

| Criterion | Check |
|-----------|-------|
| Cap 50, dispose | Test: `ScrapeViewModelShould.KeepTheNewestFiftySavesAndDisposeTheRest` |
| Clear on run | Test: `ScrapeViewModelShould.ClearTheGalleryWhenARunStarts` |
| Sharp decode | Test: `ThumbnailLoaderShould.DecodeAtTheLargestTileWidth` |
| Size restored | Test: `UiPreferencesShould.RestoreTheSavedTileSize` |
| Missing/corrupt | Test: `UiPreferencesShould.UseTheDefaultWhenTheFileIsMissingOrCorrupt` |
| Not exported | Test: `ConfigurationExportShould.NotIncludeTheTileSize` |
| `T` toggles gallery | Test: update `MainWindowShortcutShould` |
| Fade-in, slider feel | Manual: run, drag slider 120 to 600; expect smooth resize, sharp tiles |
| Build, tests, lint | Gate |

Tests to write first: the named tests above.

Definition of done: as S1, with PRD requirements 7 to 11 and 15 covered.

### S5 (#755): Blurred backdrop and wallpaper accent

Goal: the latest save, blurred and darkened, fills the window and cross-fades;
its colour drives the accent, reset when no run image is shown.

PRD requirements: 12, 13, 14, 15 (backdrop part).

Scope in: decode a small backdrop copy and scale it up under a blur effect and
dark overlay in `MainWindow.axaml`; cross-fade transition; an accent calculator
(average or dominant hue from the small copy, kept readable) applied through one
resource override so it reverts in one place; `T` hides the backdrop with the
gallery. Scope out: theme switching.

Acceptance criteria:

- Given a mostly red wallpaper is saved, then the accent is a red hue; given a
  new run starts, then the accent is the theme default.

Main files: `Application/MainWindow.axaml(.cs)`, `ScrapeViewModel.cs`,
`ThumbnailLoader.cs`, new `Application/AccentColour.cs`, `App.axaml`, tests.

Conflict hotspots: none (wave 3 alone).

Verification:

| Criterion | Check |
|-----------|-------|
| Red hue | Test: `AccentColourShould.TakeARedHueFromAMostlyRedImage` |
| Reset on run | Test: `ScrapeViewModelShould.ResetTheAccentWhenARunStarts` |
| Backdrop, blur, fade | Manual: run; expect blurred wallpaper behind pages, cross-fade per save, text readable |
| Accent applied | Manual: expect buttons, pills, slider take the wallpaper's hue |
| Build, tests, lint | Gate |

Tests to write first: the two named tests above.

Definition of done: as S1, with PRD requirements 12 to 15 covered.

## Epic acceptance

- [ ] Rail with four entries, Run first: S1,
  `MainWindowViewModelShould.ListFourDestinationsWithRunSelected`.
- [ ] Pills save modes: S1,
  `ScrapeViewModelShould.SaveTheModesTurnedOnByThePills`.
- [ ] Tags page reloads: S1,
  `MainWindowViewModelShould.ReloadTheTagsWhenTheTagsPageIsShown`.
- [ ] Locale parity: S1 onward, `LocalisationShould`.
- [ ] Counters: S2,
  `WallpaperIngestionShould.CountKnownIgnoredFailedAndDownloadedWallpapers`.
- [ ] 429 countdown: S3, `ScrapeViewModelShould.CountDownToTheRetryThenHide`.
- [ ] Queued badge: S3,
  `WallhavenRateLimitingHandlerShould.ReportQueuedWhileWaitingForAPermit`.
- [ ] Gallery cap 50: S4,
  `ScrapeViewModelShould.KeepTheNewestFiftySavesAndDisposeTheRest`.
- [ ] Slider restored, not exported: S4, `UiPreferencesShould`,
  `ConfigurationExportShould.NotIncludeTheTileSize`.
- [ ] Missing or corrupt prefs: S4,
  `UiPreferencesShould.UseTheDefaultWhenTheFileIsMissingOrCorrupt`.
- [ ] Accent from wallpaper, reset on run: S5, `AccentColourShould`,
  `ScrapeViewModelShould.ResetTheAccentWhenARunStarts`.
- [ ] Visual behaviour (pages, fade-in, blur, accent): S1, S4, S5 manual steps,
  signed off by the owner.

Independent verifier prompt: "Check each criterion in the epic acceptance
checklist against the merged code on main. Run the named tests and the gate
commands. Report pass or fail per criterion with evidence. Change nothing."

## Assumptions and decisions

- 2026-12-13: wave 2 slices run in parallel; second merger rebases.
- 2026-12-13: view behaviour is checked by hand; no Avalonia.Headless.
- The scraper builds its own rail view model instead of referencing CloudSync
  Presentation, keeping its only CloudSync dependency IPC.
- File counts are estimates.
