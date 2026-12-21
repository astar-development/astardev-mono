# Spec Delta

## Purpose

Defines the photo index: the photo manager's own database of what it learns about CloudSync's image files, how it follows the daemon's listing, and the background stages that read each photo, with their progress and pause.

## ADDED Requirements

### Requirement: Own database
The photo manager SHALL keep its own SQLite database at `$XDG_DATA_HOME/astardev-photomanager/photos.db`, created and migrated on first use, in write-ahead logging mode.
It SHALL hold what the photo manager learns about photos and the user's decisions, never CloudSync's state.
Each photo SHALL be keyed by CloudSync's item id.

#### Scenario: First use
- **WHEN** the photo manager starts with no database
- **THEN** the folder and database are created before the first sync

### Requirement: Following the daemon
The index SHALL sync from the daemon's `ListImageFiles` on start and then every `PhotoIndex:SyncInterval` (5 minutes by default), in pages of up to 1,000.
The first run SHALL list every image file; later runs SHALL ask only for changes since the first page of the last complete run and drop the items the daemon says were removed.
When the daemon asks for a full resync, the run SHALL list everything again and drop every photo it did not see.

#### Scenario: Full resync
- **WHEN** the daemon answers that a full resync is required
- **THEN** every image file is listed again and photos not seen are dropped

### Requirement: Sync progress and recovery
Each page SHALL be committed with the run's progress, so a run cut short carries on where it was.
A photo whose local hash changed SHALL be queued for every processing stage again.
When the daemon is down the run SHALL say so and try again after 15 seconds.
The Indexing tab SHALL show the progress, such as "Indexing photos: 312,000 of 498,000".

#### Scenario: Restart mid-listing
- **WHEN** the app stops after 300 of 500 pages and starts again
- **THEN** the listing carries on after the last committed page

#### Scenario: Edited photo
- **WHEN** a photo's content changes in CloudSync
- **THEN** its metadata, hash and later stages are done again

### Requirement: Processing stages
Each processing stage, such as reading metadata or hashing, SHALL work through the photos on disk it still has to do, in batches of 100 committed together, on one or two threads.
A stage SHALL record per photo whether it is pending, done, failed or skipped, with the reason for a failure or skip.
A photo not on disk SHALL stay pending until it is.

#### Scenario: Photo only online
- **WHEN** a photo is only at the provider
- **THEN** it stays pending in every stage until it is on disk

### Requirement: Stage scheduling and pause
A result SHALL be dropped when the sync changed the photo's file meanwhile, and the photo done again later.
After doing everything a stage SHALL look again every minute.
The user SHALL pause and resume each stage; a pause SHALL take effect after the batch under way.

#### Scenario: Pause
- **WHEN** the user pauses hashing mid-batch
- **THEN** the batch under way is committed and no new batch starts until resumed

### Requirement: Photo metadata
The metadata stage SHALL read each photo's date taken, UTC offset, dimensions, orientation, camera make and model, GPS position, sub-second time and burst id.
SVG, ICO and animated GIF files SHALL be skipped; HEIC and RAW files SHALL be read like any other.
`PhotoIndex:MetadataThreads` SHALL set 1 or 2 threads, 1 by default.

#### Scenario: SVG
- **WHEN** the index holds an SVG file
- **THEN** the metadata stage skips it with a reason

### Requirement: Date taken
The date taken SHALL be the camera's EXIF `DateTimeOriginal` as wall-clock time.
When the photo records no date, it SHALL be the file's modified time in this machine's time zone, marked estimated.

#### Scenario: No EXIF date
- **WHEN** a photo records no date
- **THEN** its date taken is its modified time and it is marked estimated

### Requirement: Perceptual hashes
After its metadata, each photo SHALL get a 64-bit dHash and pHash, taken with the photo upright by its orientation.
HEIC and RAW files SHALL be hashed from their embedded JPEG preview and skipped without one; SVG, ICO and animated GIF files SHALL be skipped.
A photo hashed by an older hashing version SHALL be hashed again.
`PhotoIndex:HashThreads` SHALL set 1 or 2 threads, 1 by default.

#### Scenario: Resized copy
- **WHEN** a photo and a resized copy are hashed
- **THEN** their pHashes differ in few bits
