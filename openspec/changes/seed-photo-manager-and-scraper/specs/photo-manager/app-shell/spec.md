# Spec Delta

## Purpose

Defines the photo manager's window and desktop integration: its grouped navigation, what it opens on, the CloudSync link status, background worker status, the tray, single instance, themes, localisation and telemetry.
The photo manager is local only and reaches CloudSync through the daemon's IPC socket, never its database.

## ADDED Requirements

### Requirement: Grouped navigation
The main window SHALL show a navigation rail of groups, each with tabs:
Home (Memories, Dashboard), Browse (Photos, Timeline, Map, Search), Organise (Events, Albums, People, Tags), Review (Duplicates, Clean-up, Storage), Personalise (Wallpaper, Notifications) and System (Settings, Indexing).
It SHALL open on Home's Memories tab.

#### Scenario: Start
- **WHEN** the photo manager opens
- **THEN** the day's memories are shown

### Requirement: Cross-screen actions
Saving a search, or the photos picked on the timeline, as an album SHALL show it on the Albums tab.
Opening a reason from the storage report SHALL show the duplicate review or the clean-up review on the kind that reason covers.

#### Scenario: Storage report to clean-up
- **WHEN** the user opens the screenshots reason of the storage report
- **THEN** the clean-up review shows its screenshots tab

### Requirement: CloudSync only through IPC
The photo manager SHALL reach CloudSync only through the daemon's IPC socket and SHALL never open CloudSync's database.
The socket SHALL be the `Ipc:SocketPath` setting when set, else `$XDG_RUNTIME_DIR/astardev-cloudsync/daemon.sock`, with `/tmp/{user}` in place of a missing `XDG_RUNTIME_DIR`.
A connection SHALL count as usable only when the daemon reports it is running.
Each check or query SHALL open its own connection and close it again.

#### Scenario: Daemon still starting
- **WHEN** the daemon answers that it is starting
- **THEN** the photo manager treats it as not reachable

### Requirement: CloudSync link status
The window SHALL show whether the CloudSync daemon is reachable, checked on start and every 15 seconds, so a CloudSync started later is picked up without a restart.

#### Scenario: CloudSync started later
- **WHEN** the daemon starts after the photo manager
- **THEN** the link shows reachable within 15 seconds

### Requirement: Background work status
A status strip SHALL summarise the background photo workers: activity, paused or failed workers, or that everything is up to date.
The Indexing tab SHALL show the photo index's progress and each worker's progress with a button to pause or resume it.

#### Scenario: Paused worker
- **WHEN** the user pauses the face worker
- **THEN** the status strip says a worker is paused

### Requirement: Tray and single instance
Closing the window SHALL hide it to the tray; only Quit on the tray menu SHALL end the app.
The tray icon SHALL offer Show and Quit, and a click on it SHALL show the window.
Only one photo manager SHALL run per user: a second launch SHALL ask the running one to show itself, on the memories when started with `--show memories`, and exit.

#### Scenario: Notification click while open
- **WHEN** a memories notification from a headless run is clicked while the app is open
- **THEN** the running window comes to the front on the memories and no second app stays running

### Requirement: Themes
The user SHALL choose System, Light or Dark on the Settings tab; the choice SHALL apply at once and be saved in the photo index, so the next start uses it before the window shows.
With no saved choice, or an index that cannot be read yet, the system theme SHALL be used.

#### Scenario: Dark chosen
- **WHEN** the user picks Dark and restarts
- **THEN** the window opens dark

### Requirement: Localisation and telemetry
Every user-visible text SHALL be localised in en-GB and es-ES, using the current UI culture.
Logs SHALL be exported over OTLP to the `OpenTelemetry:OtlpEndpoint` setting under the service name `astardev-photo-manager`.
No log message SHALL include a photo's path, a place or a person's name.

#### Scenario: Worker log line
- **WHEN** a background worker logs a committed batch
- **THEN** the line gives counts and no path
