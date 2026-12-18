# cloudsync/file-search Specification

## Purpose

Defines the Search screen: finding synced files of every account by category, term, name, size, account, modified time and type; finding and removing byte-identical copies; and thumbnails that never read a file stored only online.

## Requirements

### Requirement: Search filters
Search SHALL combine every filter with AND: account, file name, size range, modified time, image types, and terms.
A name SHALL match every word in any order, ignoring case and accents and taking every character literally, and SHALL match folder names and words inside terms only when the user asks.
Terms SHALL match any chosen term of a category and every chosen category, through active terms only.
A size that is not a usable number SHALL be refused, and sizes SHALL be sent in bytes.

#### Scenario: Two categories
- **WHEN** the user picks two terms of one category and one term of another
- **THEN** files match either of the first two and the third

#### Scenario: Folder words
- **WHEN** the name filter matches only a folder name and folders are not ticked
- **THEN** the file is not found

### Requirement: Search results
Results SHALL list files only, each with its name, path, size, categories and account, at most a hundred per page, ordered by the daemon from the first page and reversed on a second choice.
A file's size SHALL be its local size when on disk, otherwise its remote size, and a file stored nowhere SHALL be left out.
Each category SHALL offer its terms with the number of files search can return for them.

#### Scenario: Paging
- **WHEN** the user moves to the next page
- **THEN** the next page of the search that was run is shown

### Requirement: Search screen state
The screen SHALL open without searching and prompt for a search until one runs.
Opened again, it SHALL keep the last results, the chosen account and terms, dropping a term that no longer exists.
When the daemon fails, the results SHALL stay with the reason.

#### Scenario: Opened again
- **WHEN** the user returns to Search without searching
- **THEN** the last results are shown

### Requirement: Thumbnails never read online-only files
Thumbnails SHALL be shown only for supported images stored locally; a file the system marks as online-only, missing, empty or over the size limit SHALL NOT be read, and its row SHALL show the term instead.
The thumbnail toggle and tile size SHALL be saved in the daemon, with tiles of 64 when no valid size is stored.

#### Scenario: Online-only file
- **WHEN** a result is an image the system marks as online-only
- **THEN** no thumbnail is read for it

### Requirement: Duplicate groups
Duplicate search SHALL group files with the same size and content hash within one account, leaving out empty, unhashed and deleted files, and SHALL treat one path under two jobs as one file.
Groups SHALL be listed most wasted space first with the wasted total and the count of files not yet hashed, applying every search filter and keeping a whole group when one copy matches.

#### Scenario: Different accounts
- **WHEN** two identical files are in different accounts
- **THEN** they are not grouped

### Requirement: Removing duplicate copies
The user SHALL choose copies to remove, never the last copy of a group, and confirm; a cancelled confirmation SHALL send nothing.
The daemon SHALL refuse to remove every copy, remove nothing when a kept or chosen copy changed, move each local copy to the trash then delete the remote copy, continue after a failure, audit each file, and refuse in recovery mode.
Where the system offers no trash, removal SHALL be disabled with the reason.

#### Scenario: Copy changed
- **WHEN** a chosen copy changed after the group was listed
- **THEN** nothing is removed

#### Scenario: Removed
- **WHEN** the user confirms removing chosen copies
- **THEN** they are trashed locally, deleted remotely and the result is shown
