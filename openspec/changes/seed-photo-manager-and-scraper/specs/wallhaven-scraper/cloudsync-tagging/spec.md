# Spec Delta

## Purpose

Defines how the Wallhaven scraper gives CloudSync each downloaded wallpaper's tags: the queue that survives a stopped daemon, how and when it is sent over IPC, what leaves the queue, and the warning about save folders CloudSync does not sync.
The daemon's side of `TagFilesByPath` and `GetFileTagging` is in `cloudsync/file-classification`.

## ADDED Requirements

### Requirement: CloudSync through IPC only
The scraper SHALL reach CloudSync only through the daemon's IPC socket and SHALL never open CloudSync's database.
The socket SHALL be the `Ipc:SocketPath` setting when set, else `$XDG_RUNTIME_DIR/astardev-cloudsync/daemon.sock`, with `/tmp/{user}` in place of a missing `XDG_RUNTIME_DIR`.
Each connection SHALL check the daemon is running before it is used; a daemon still starting or in another state SHALL count as not available.

#### Scenario: Daemon starting
- **WHEN** the daemon answers but is still starting
- **THEN** the scraper treats it as not available and sends nothing

### Requirement: Queued tags
Each downloaded wallpaper's non-ignored tags SHALL be queued in the scraper's database with the file's full path, the tag name and the Wallhaven tag category as the CloudSync category name.
Scraping SHALL never wait for CloudSync: with the daemon down, tags stay queued.

#### Scenario: Daemon stopped
- **WHEN** a wallpaper downloads while the daemon is stopped
- **THEN** its tags are queued and the scrape carries on

### Requirement: Sending the queue
On start and every 30 seconds the scraper SHALL try once to send every queued file.
A queued file no longer on disk SHALL leave the queue without being sent.
The rest SHALL be sent with `TagFilesByPath`, each file's distinct tags together, in batches whose JSON stays within 256 KiB; a single larger file SHALL go alone.
Logs SHALL give counts only, never a path.

#### Scenario: Daemon down
- **WHEN** the daemon cannot be reached
- **THEN** the queue is unchanged

### Requirement: Leaving the queue
After each accepted batch the scraper SHALL read `GetFileTagging`: a file tagged or outside every sync scope SHALL leave the queue; a file the daemon has not recorded yet SHALL stay for the next try.
A refused batch, or a failed read, SHALL stop the try and leave the queue as it was.

#### Scenario: File not recorded yet
- **WHEN** the daemon says a sent file is not known yet
- **THEN** its tags stay queued and are sent again 30 seconds later

#### Scenario: Outside every scope
- **WHEN** the daemon says a sent file is outside every sync scope
- **THEN** its tags leave the queue

### Requirement: Save folder warning
On start and every 30 seconds the scraper SHALL check the base and famous save folders, skipping blank ones, against CloudSync's sync jobs and scopes (`GetSyncJobs`, `GetSyncScopes`).
A folder SHALL count as inside when it lies in a job's local root and the most specific scope covering it is selected, not excluded.
The main window SHALL warn, naming the folders outside every sync scope; the warning SHALL block nothing.

#### Scenario: Folder outside every scope
- **WHEN** the famous folder is not inside any job's selected scope
- **THEN** the window warns that its wallpapers will get no tags in CloudSync, and scraping still runs

#### Scenario: Excluded subfolder
- **WHEN** the base folder sits in an excluded scope below a selected one
- **THEN** it counts as outside

### Requirement: Save folders not checked
When the check cannot reach the daemon, the warning SHALL say CloudSync is still starting during the first 5 minutes after launch while the daemon reports it is starting, else that the folders could not be checked.

#### Scenario: CloudSync slow to start
- **WHEN** the daemon is still starting two minutes after the scraper launched
- **THEN** the warning says CloudSync is still starting
