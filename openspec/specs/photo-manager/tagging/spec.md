# photo-manager/tagging Specification

## Purpose

Defines how files get user tags: from other programs such as the Wallhaven scraper, by local path over a local socket, and from the photo manager's own place, people and AI tags.

## Requirements

### Requirement: Tag requests from other programs
While it runs, including in the tray, the photo manager SHALL accept requests to tag and untag files by absolute local path on a socket only the user can open.
It SHALL report each path as tagged, not yet known or outside every synced folder.

#### Scenario: Unknown and outside paths
- **WHEN** a request names an indexed file, a file not yet indexed and a path outside every synced folder
- **THEN** each is reported as tagged, not yet known and outside

#### Scenario: Synced folders cannot be read
- **WHEN** a path is not indexed and CloudSync cannot be reached
- **THEN** it is reported as not yet known, never as outside

### Requirement: Tagging a file by path
Tagging SHALL find each category by name ignoring case and each term by its compared text, adding missing ones as active external terms, and SHALL never change an existing term.
An ignored term SHALL NOT be tagged. The tags SHALL be user tags, so a reclassify keeps them.

#### Scenario: Existing term
- **WHEN** a program tags a file with a term the user has edited
- **THEN** the term keeps its text, source and status and the file is tagged

### Requirement: Untagging a file by path
Untagging SHALL remove only each named file's tag, keep the term for other files, and add no term or category.
Repeating it SHALL be safe, and a request that names no file SHALL be refused.

#### Scenario: Shared term
- **WHEN** a program untags one of two files tagged with the same term
- **THEN** only that file's tag is removed

### Requirement: Scraper tags wait for the photo manager
The Wallhaven scraper SHALL send its tags to the photo manager, keep them queued while the photo manager is closed or does not know the file yet, and drop a file that is tagged, outside every synced folder or gone from disk.

#### Scenario: Photo manager closed
- **WHEN** the scraper downloads wallpapers while the photo manager is closed
- **THEN** their tags stay queued and are sent once it runs

### Requirement: The photo manager's own tags
Place, people and accepted AI tags SHALL be stored directly as user tags, without CloudSync running, and removed when the place, person or AI tag no longer applies.
AI tags SHALL be scored against the active terms of the Object, Colour, Clothing, Car and Scene categories.

#### Scenario: Person renamed
- **WHEN** the user renames a person
- **THEN** that person's photos lose the old name's tag and get the new one
