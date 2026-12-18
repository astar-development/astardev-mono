# cloudsync/navigation-and-shell Specification

## Purpose

Defines how users move around the CloudSync client: the primary destinations and advanced screens, deep links into a screen, the startup screen, the status bar, and, for the desktop client, a single running instance and a window that closes to the tray.

## Requirements

### Requirement: Primary destinations
The client SHALL offer ten primary destinations, in this order: Dashboard, Queue, Conflicts, Activity, History, Audit, Providers, Classifications, Search and Settings.
It SHALL land on the Dashboard, with its entry selected.
Every screen SHALL have a localised title and glyph.

#### Scenario: Landing
- **WHEN** the client has connected to the daemon
- **THEN** the Dashboard is shown and selected

#### Scenario: Choosing a destination
- **WHEN** the user selects a destination
- **THEN** its screen is shown

### Requirement: Advanced screens sit under Settings
Metrics, Logs, Traces and Diagnostics SHALL be reached from Settings, not from the primary destinations.
While one is shown, Settings SHALL stay selected and the screen SHALL offer a way back to Settings; other screens SHALL NOT offer it.

#### Scenario: Opening Logs
- **WHEN** the user opens Logs from Settings
- **THEN** Logs is shown, Settings stays selected and a way back to Settings is offered

### Requirement: Deep links
Navigation SHALL accept a target with the screen, such as a conflict or an operation, and the screen SHALL show that target once loaded.
A blank target SHALL count as no target.
Navigating to a screen that is not registered SHALL fail and leave the current screen shown.
Each screen SHALL be told when it is hidden or shown.

#### Scenario: Link to an operation
- **WHEN** a link opens History with an operation id
- **THEN** that operation's details open once the list has loaded

#### Scenario: Unknown screen
- **WHEN** navigation names a screen that is not registered
- **THEN** navigation fails and the current screen stays

### Requirement: Startup screen
Until the client has connected to the daemon, it SHALL show a starting-up screen with the daemon's startup step, holding each message for a minimum time and ending on a connected message.
If no connection happens within the startup timeout, it SHALL say the daemon cannot be reached.

#### Scenario: Daemon starting
- **WHEN** the daemon reports its startup steps
- **THEN** each step is shown in turn until the connected message

#### Scenario: Timeout
- **WHEN** the daemon does not answer within the startup timeout
- **THEN** the client says the daemon cannot be reached

### Requirement: Status bar
A status bar SHALL show the daemon's values (provider health, queue activity, errors and last activity), follow changes the daemon pushes, word errors for their count, say when nothing has happened yet, and say disconnected while the daemon link is down.
Each status SHALL show text and an icon as well as colour.

#### Scenario: Link down
- **WHEN** the daemon link drops
- **THEN** the status bar says disconnected

### Requirement: One desktop instance
The desktop client SHALL run as a single instance.
A second start SHALL hand over to the running instance and exit successfully; if a single instance cannot be enforced, startup SHALL fail.

#### Scenario: Second start
- **WHEN** the desktop client is started while it is already running
- **THEN** the new process hands over and exits successfully

### Requirement: Closing the desktop window keeps CloudSync running
Closing the desktop client's main window SHALL hide it, not exit, and synchronisation SHALL continue.
The client SHALL exit only through the tray menu's exit command.

#### Scenario: Window closed
- **WHEN** the user closes the main window
- **THEN** the window hides and the client keeps running

#### Scenario: Exit
- **WHEN** the user chooses exit from the tray menu
- **THEN** the client exits
