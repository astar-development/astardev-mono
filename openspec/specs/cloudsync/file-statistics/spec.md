# cloudsync/file-statistics Specification

## Purpose

Defines the read-only queries other programs, such as the photo manager, use over IPC to learn about CloudSync's files: statistics about the stored files, and a paged, incremental listing of the image and video files, without ever reading CloudSync's database.

## Requirements

### Requirement: File statistics
`GetFileStatistics` SHALL count stored files and their total size, leaving out folders and files stored neither on disk nor at the provider.
It SHALL count every account, or one account when asked, and only images when asked.
A file's size SHALL be its size on disk when it is there, otherwise at the provider.
A store that cannot be read SHALL fail the query with a message fit for display.

#### Scenario: No files
- **WHEN** there are no files
- **THEN** every count and total is zero

#### Scenario: One account
- **WHEN** the query names an account
- **THEN** only that account's files are counted

### Requirement: New files
The statistics SHALL count the files first seen since local midnight today, since local midnight on Monday of this week, and since local midnight on the first of this month, in the daemon's local time; a file seen today SHALL count in all three.
They SHALL also give a count for each of the last 30 local days, oldest first, ending today.

#### Scenario: Sunday
- **WHEN** today is a Sunday
- **THEN** this week starts six days back, on Monday

### Requirement: Size bands and largest files
Size bands SHALL be listed largest first, from 1 GB, 100 MB, 10 MB, 1 MB, 100 kB and 0 bytes, each up to the next band's floor, every band listed even when empty.
The largest files SHALL be listed biggest first with their account, as many as asked from 0 to 100 (default 20), a count outside that range brought into it.

#### Scenario: Largest count out of range
- **WHEN** a client asks for 500 largest files
- **THEN** at most 100 are listed

### Requirement: Types and categories
Types SHALL group files by lower-case extension without the dot, most files first, at most 50.
Each category SHALL count the files with an active term in it, a file counting once in each of its categories, with the files no active term categorises counted apart.

#### Scenario: Two categories
- **WHEN** a file has active terms in two categories
- **THEN** it counts once in each category and not as uncategorised

#### Scenario: Many types
- **WHEN** the files have more than 50 extensions
- **THEN** only the 50 with most files are listed

### Requirement: What counts as an image
One list of image extensions, compared ignoring case, SHALL decide what an image is for both the statistics and the image listing.
The listing SHALL add the video extensions only when the client asks for videos.

#### Scenario: Videos not asked for
- **WHEN** a client lists image files without asking for videos
- **THEN** no video file is listed

### Requirement: Image file listing
`ListImageFiles` SHALL list the image files of every account, leaving out folders and files stored nowhere.
Each file SHALL carry its account, path below the sync root, size and modified time (on disk when there, otherwise at the provider), its local path and hash only when on disk, when it was first seen, and its active terms, categories and place terms.
In recovery mode the listing SHALL be refused.

#### Scenario: Online-only file
- **WHEN** a file is only at the provider
- **THEN** it is listed with the provider's size and time and no local path or hash

#### Scenario: Recovery mode
- **WHEN** a client lists image files while the daemon is in recovery mode
- **THEN** the request fails with a message fit for display

### Requirement: Listing pages
Pages SHALL be read in item id order, after the last item of the previous page, never by offset.
A page SHALL hold at most the number asked, from 1 to 1,000, and fewer when more would not fit one IPC message.
The next-page cursor SHALL be empty only on the last page.

#### Scenario: Long paths
- **WHEN** a page's files would not fit one message
- **THEN** the page is cut short and the next page continues after the last entry kept

### Requirement: Incremental listing
Each page SHALL carry a change cursor read before the page was read.
Given a cursor, the listing SHALL return only files changed after it (local hash or path changed, a term link added or removed, a term ignored) and the items removed after it (deleted, now stored nowhere, or their account removed); a file seen again unchanged SHALL NOT be listed.
A change committed while a listing runs SHALL NOT be skipped by the next listing.

#### Scenario: Nothing changed
- **WHEN** a client lists again with the cursor of its last complete listing and nothing changed
- **THEN** no file and no removed item is listed

#### Scenario: Account removed
- **WHEN** an account was removed after the cursor
- **THEN** its images are listed as removed

### Requirement: Full resync
Removed items SHALL be remembered for about 30 days.
A cursor older than the remembered removals, or one the daemon never issued, SHALL return an empty page that asks the client to list every file again without a cursor.

#### Scenario: Stale cursor
- **WHEN** a client passes a cursor older than the remembered removals
- **THEN** the page is empty and asks for a full resync
