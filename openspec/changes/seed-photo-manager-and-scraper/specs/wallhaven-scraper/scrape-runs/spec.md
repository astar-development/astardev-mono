# Spec Delta

## Purpose

Defines a scrape run of the Wallhaven scraper: which modes run and in what order, where each mode starts and stops, how search categories resume and are skipped, how a run is cancelled, and what the run reports.

## ADDED Requirements

### Requirement: Modes and their order
A run SHALL scrape the modes switched on, always in the order Hot, Top, then Categories.
A new configuration SHALL have Categories on and Hot and Top off.
A mode that fails SHALL be counted and the next mode SHALL still run.
The modes ticked on the Run page SHALL be saved when the run starts, whether or not the settings were saved.

#### Scenario: All modes on
- **WHEN** Hot, Top and Categories are all on
- **THEN** Hot runs first, then Top, then Categories

#### Scenario: Hot fails
- **WHEN** the Hot list cannot be fetched
- **THEN** Hot counts as one failed search and Top and Categories still run

### Requirement: One run at a time
Only one run SHALL happen at a time: Run SHALL be unavailable while a run is going.
While a run is going, the settings editor SHALL refuse Save and Import, because they rewrite the search categories whose progress the run is saving.
When a run ends the settings editor SHALL reload, so it shows the new progress and the modes used.

#### Scenario: Save during a run
- **WHEN** the user saves the settings while a run is going
- **THEN** nothing is saved

### Requirement: Hot and Top lists
Hot SHALL scrape Wallhaven's hot list of people at every purity without AI art; Top SHALL scrape the saved Top search path.
Both SHALL start at page 1 every run and go on to the last page Wallhaven reports, keeping no progress.
Wallpapers of Hot SHALL be saved under the category name `Hot Wallpapers` and those of Top under `Top Wallpapers`.

#### Scenario: Second run of Hot
- **WHEN** Hot runs again after a complete run
- **THEN** it starts at page 1 and skips the wallpapers it saved before by their ids

### Requirement: Hot and Top failures
A page that cannot be fetched SHALL stop the list and count as one failed search.
A site address that is not an absolute URL, or an empty Top search path, SHALL fail the list without a request.

#### Scenario: No Top path
- **WHEN** the Top search path is blank
- **THEN** Top fails as one search and no request is sent

### Requirement: Categories resume and restart
Categories SHALL search each included search category, by name ignoring case, for its Wallhaven tag id.
A category SHALL resume at the page after its last complete page.
When Wallhaven's total or page count differs from the stored one, a resumed category SHALL restart at page 1.
A category whose last complete page is its last page and whose total and page count are unchanged SHALL be skipped after reading one page.

#### Scenario: Complete and unchanged
- **WHEN** a category's progress is page 12 of 12 and Wallhaven still reports 12 pages and the same total
- **THEN** no wallpaper is fetched for it

#### Scenario: Total changed
- **WHEN** a category with progress at page 5 finds Wallhaven's total changed
- **THEN** it restarts at page 1

### Requirement: Category progress
Progress SHALL be saved after each complete page.
Once a page is incomplete, no later page of that category SHALL save progress in that run, so the next run resumes at the page to retry.
A category that fails SHALL be logged and counted, and the next category SHALL still run.

#### Scenario: Failed wallpaper on page 3
- **WHEN** a wallpaper on page 3 fails and pages 4 and 5 succeed
- **THEN** the stored progress stays at page 2

### Requirement: Recently scraped categories are skipped
A category that reaches its last page, or is found complete and unchanged, SHALL be stamped with today's local date.
For the next seven days, runs SHALL skip it without a request.

#### Scenario: Finished yesterday
- **WHEN** a category was finished yesterday
- **THEN** today's run skips it without searching Wallhaven

#### Scenario: Finished eight days ago
- **WHEN** a category was finished eight days ago
- **THEN** today's run searches it again

### Requirement: Cancel
Cancel SHALL stop the whole run; the category pages already complete SHALL keep their progress.
The status SHALL say the run was cancelled.

#### Scenario: Cancel mid-category
- **WHEN** the user cancels on page 7 of a category after pages 1 to 6 completed
- **THEN** the category's progress is page 6

### Requirement: Run progress and summary
While a run goes, the status SHALL show the current search, its page, its page count and the wallpapers downloaded so far.
The run SHALL count wallpapers downloaded, skipped because their ids were known, newly ignored, and failed; a new run SHALL start the counts at zero.
At the end the status SHALL give the downloaded count and, when any search failed, how many failed.
A run that cannot load or save its configuration SHALL not start and SHALL show why.

#### Scenario: Run with a failed category
- **WHEN** a run downloads 40 wallpapers and one category fails
- **THEN** the status reports 40 downloaded and 1 failed search
