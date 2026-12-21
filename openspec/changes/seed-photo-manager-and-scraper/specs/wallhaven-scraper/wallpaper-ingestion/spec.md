# Spec Delta

## Purpose

Defines what the Wallhaven scraper does with each wallpaper on a search page: which are skipped, how their tags are judged, which are ignored, and where and how a downloaded wallpaper is saved.

## ADDED Requirements

### Requirement: Known wallpapers are skipped
A wallpaper whose id was downloaded or ignored before SHALL be skipped without a request, even when its file was later moved or deleted.
The disk SHALL never be checked to decide this.
When the known ids cannot be read, every wallpaper on the page SHALL count as failed and the page SHALL be incomplete.

#### Scenario: Deleted file
- **WHEN** a wallpaper downloaded last week was deleted from disk
- **THEN** it is skipped and not downloaded again

### Requirement: Tag flags
For each wallpaper not known, the scraper SHALL read its tags from Wallhaven and keep one flag set per distinct tag: ignore, is name and famous.
A stored tag SHALL keep its flags and take Wallhaven's current name and category.
The flags SHALL be stored before the wallpaper is ignored or downloaded.

#### Scenario: Edited flag
- **WHEN** the user marked a tag not famous and Wallhaven renames it
- **THEN** it keeps the user's flags under the new name

### Requirement: Flags of a new tag
A new tag SHALL not be ignored.
It SHALL be a name when its category is one of the person categories (ignoring case) and its name starts upper-case.
It SHALL be famous only when it is a name in the famous people list (ignoring case).

#### Scenario: New model tag
- **WHEN** a new tag "Jane Doe" in category "Models" is seen and "Jane Doe" is in the famous people list
- **THEN** it is stored as a name and famous, not ignored

#### Scenario: Descriptive tag
- **WHEN** a new tag "finger pointing" in category "Models" is seen
- **THEN** it is not a name, because it does not start upper-case

### Requirement: Ignored tags
A wallpaper with any tag flagged ignore SHALL not be downloaded, and its id SHALL be remembered as ignored.

#### Scenario: Ignored tag
- **WHEN** a wallpaper carries a tag flagged ignore
- **THEN** nothing is downloaded, the id is stored as ignored, and the wallpaper counts as ignored

### Requirement: Save location
The save root SHALL be the famous folder when any tag is famous, else the base folder.
Below it SHALL come the name and famous tags, slugged and joined by `_`, when there are any; then the search's category name slugged; then the file name.
The file name SHALL be the famous tags with spaces as `_`, joined by `_`, then `_` and the wallpaper id and extension; or the id and extension when no tag is famous.
The names segment and the famous prefix SHALL each be cut to 100 characters.

#### Scenario: Famous person in Hot
- **WHEN** a wallpaper with id `abc123` and famous tag "Jane Doe" is saved by Hot as a JPEG
- **THEN** its path is `{famous root}/jane-doe/hot-wallpapers/Jane_Doe_abc123.jpg`

#### Scenario: No famous tag
- **WHEN** a wallpaper with id `abc123` and no name tags is saved by category "Beach Life"
- **THEN** its path is `{base root}/beach-life/abc123.jpg`

### Requirement: Extension and safe paths
The extension SHALL come from the MIME type Wallhaven reports (JPEG, PNG, GIF, WebP), else from the image URL, else `.jpg`.
The wallpaper SHALL fail, without a download, when the root is not set, the id is not letters and digits only, or the path would leave the root.

#### Scenario: Hostile id
- **WHEN** Wallhaven sends an id containing `../`
- **THEN** the wallpaper fails and nothing is written

### Requirement: Download and record
A download SHALL be written to `{path}.part` and renamed to the path when complete, replacing any file there; a `.part` file SHALL never be left behind.
Once saved, the wallpaper's id SHALL be stored as downloaded and its non-ignored tags queued for CloudSync in the same save.
A wallpaper that fails SHALL be logged, count as failed and make its page incomplete; the rest of the page SHALL still run.

#### Scenario: Download cut off
- **WHEN** the connection drops halfway through an image
- **THEN** no file or `.part` file is left, the id is not stored, and the page is incomplete
