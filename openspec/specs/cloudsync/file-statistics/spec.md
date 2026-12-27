# cloudsync/file-statistics Specification

## Purpose

Defines the read-only listing other programs, such as the photo manager, use over IPC to learn about CloudSync's files: paged, incremental, and covering images, videos and other files as asked, without ever reading CloudSync's database.

## Requirements

### Requirement: What counts as an image
One list of image extensions, compared ignoring case, SHALL decide what an image is for the file listing.
The listing SHALL add the video extensions only when the client asks for videos, and every other file only when the client asks for other files.

#### Scenario: Videos not asked for
- **WHEN** a client lists image files without asking for videos
- **THEN** no video file is listed

#### Scenario: Other files asked for
- **WHEN** a client asks for videos and other files
- **THEN** every stored file is listed, each saying whether it is an image, a video or another file

### Requirement: Image file listing
`ListImageFiles` SHALL list the image files of every account, leaving out folders and files stored nowhere.
Each file SHALL carry its account, path below the sync root, size and modified time (on disk when there, otherwise at the provider), its local path and hash only when on disk, when it was first seen, and its kind.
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
Given a cursor, the listing SHALL return only files changed after it (local hash or path changed) and the items removed after it (deleted, now stored nowhere, or their account removed); a file seen again unchanged SHALL NOT be listed.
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
