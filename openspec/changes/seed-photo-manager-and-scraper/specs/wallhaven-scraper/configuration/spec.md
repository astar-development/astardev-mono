# Spec Delta

## Purpose

Defines the Wallhaven scraper's own data and settings: what its database holds and where, the settings a new scraper starts with, the settings editor, importing the old scraper's configuration, exporting, and keeping the API key secret.

## ADDED Requirements

### Requirement: The scraper's own database
The scraper SHALL keep its data in its own SQLite database, `~/.config/astardev-wallhaven-scraper/wallhaven-scraper.db` on Linux, created and migrated on start.
When the database cannot be opened or migrated, the settings page SHALL show why.

#### Scenario: First start
- **WHEN** the scraper starts with no database
- **THEN** the folder and database are created and the settings editor shows the defaults

### Requirement: Scraper data only
The database SHALL hold only scraper data: settings and API key, search categories with progress, person categories, famous people, tag flags, downloaded and ignored wallpaper ids, and tags queued for CloudSync.
It SHALL never hold file sizes, hashes or image dimensions.

#### Scenario: Downloaded wallpaper
- **WHEN** a wallpaper is downloaded
- **THEN** only its id and queued tags are stored, not its size or hash

### Requirement: Defaults
A new scraper SHALL start with the site `https://wallhaven.cc/`, a Categories search of people at every purity without AI art, newest first, and a Top search of the month's toplist of people at every purity without AI art.
It SHALL start with no search categories, no API key and no save folders.
It SHALL start with the person categories Celebrities, Models, Pornstars, Other Figures, Actress and Musicians, and a built-in list of famous people.

#### Scenario: Fresh settings
- **WHEN** nothing has been saved yet
- **THEN** the editor shows the Wallhaven address and the six default person categories

### Requirement: Settings editor
The editor SHALL edit the site address, the search prefix and suffix, the Top search path, the legacy root and save folders, the base and famous save folders, the API key, the person categories and the famous people (one per line), and whether each search category is included.
Adding a search category SHALL need a numeric tag id; it starts with no progress and included.
Removing a category SHALL drop it and its progress on save.

#### Scenario: Non-numeric tag id
- **WHEN** the user adds a category with tag id `abc`
- **THEN** no category is added and the status says the tag id is invalid

### Requirement: Saving settings
Save SHALL replace the stored settings, search categories, person categories and famous people in one transaction, trimming fields and dropping blank and duplicate lines.
A web search path (`search?`, with or without a leading `/`) in the search prefix or Top path SHALL be rewritten to the API search (`api/v1/search?`) on save and import.
Stored paths SHALL have been rewritten the same way once on upgrade.

#### Scenario: Web search prefix
- **WHEN** the user saves the prefix `/search?q=id:`
- **THEN** it is stored as `/api/v1/search?q=id:`

### Requirement: Import
Import SHALL read the old scraper's `scrapeConfiguration` JSON, or this app's export, and save it in place of the configuration.
It SHALL take the working settings, folders, search categories with their progress, person categories and famous people; it SHALL never read the old login credentials or dead settings.
A file that is not JSON or has no `scrapeConfiguration.searchConfiguration` SHALL change nothing and the status SHALL say why.

#### Scenario: Old scraper's file
- **WHEN** the owner imports the old scraper's JSON with credentials and category progress
- **THEN** the categories and progress appear and no credential is stored

### Requirement: What import keeps
A category whose tag id is not a whole number SHALL be skipped and the status SHALL say how many were skipped.
When the file has no API key, person categories or famous people, the current ones SHALL be kept.
The current mode toggles SHALL always be kept.

#### Scenario: Bad tag id
- **WHEN** an imported category's id is `"n/a"`
- **THEN** that category is skipped and counted

### Requirement: Export
Export SHALL write the editor's configuration in the `scrapeConfiguration` shape import reads, as indented JSON.
The API key SHALL be left out unless the user turns on including it for the export.

#### Scenario: Default export
- **WHEN** the user exports without turning on the API key option
- **THEN** the file holds no API key

### Requirement: API key secrecy
The API key SHALL never be logged or displayed; the editor SHALL show it only in a masked box, and any text made from it SHALL read `[set]` or `[none]`.

#### Scenario: Error mentioning settings
- **WHEN** a save fails and its reason is logged
- **THEN** the log line holds no API key
