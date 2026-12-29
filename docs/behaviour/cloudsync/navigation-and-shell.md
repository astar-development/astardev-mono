# Navigation and shell

Defines how users move around the CloudSync client: the primary destinations and advanced screens, deep links into a screen, the startup screen, the status bar, and, for the desktop client, a single running instance, a window that closes to the tray and a window that reopens where it was.

## Primary destinations
The client SHALL offer eight primary destinations, in this order: Dashboard, Queue, Conflicts, Activity, History, Audit, Providers and Settings.
It SHALL land on the Dashboard, with its entry selected.
Every screen SHALL have a localised title and glyph.

### Example: Landing
- **WHEN** the client has connected to the daemon
- **THEN** the Dashboard is shown and selected

### Example: Choosing a destination
- **WHEN** the user selects a destination
- **THEN** its screen is shown

## Advanced screens sit under Settings
Metrics, Logs, Traces and Diagnostics SHALL be reached from Settings, not from the primary destinations.
While one is shown, Settings SHALL stay selected and the screen SHALL offer a way back to Settings; other screens SHALL NOT offer it.

### Example: Opening Logs
- **WHEN** the user opens Logs from Settings
- **THEN** Logs is shown, Settings stays selected and a way back to Settings is offered

## Deep links
Navigation SHALL accept a target with the screen, such as a conflict or an operation, and the screen SHALL show that target once loaded.
A blank target SHALL count as no target.
Navigating to a screen that is not registered SHALL fail and leave the current screen shown.
Each screen SHALL be told when it is hidden or shown.

### Example: Link to an operation
- **WHEN** a link opens History with an operation id
- **THEN** that operation's details open once the list has loaded

### Example: Unknown screen
- **WHEN** navigation names a screen that is not registered
- **THEN** navigation fails and the current screen stays

## Startup screen
Until the client has connected to the daemon, it SHALL show a starting-up screen with the daemon's startup step, holding each message for a minimum time and ending on a connected message.
If no connection happens within the startup timeout, it SHALL say the daemon cannot be reached.

### Example: Daemon starting
- **WHEN** the daemon reports its startup steps
- **THEN** each step is shown in turn until the connected message

### Example: Timeout
- **WHEN** the daemon does not answer within the startup timeout
- **THEN** the client says the daemon cannot be reached

## Status bar
A status bar SHALL show the daemon's values (provider health, queue activity, errors and last activity), follow changes the daemon pushes, word errors for their count, say when nothing has happened yet, and say disconnected while the daemon link is down.
Each status SHALL show text and an icon as well as colour.

### Example: Link down
- **WHEN** the daemon link drops
- **THEN** the status bar says disconnected

## One desktop instance
The desktop client SHALL run as a single instance.
A second start SHALL hand over to the running instance and exit successfully; if a single instance cannot be enforced, startup SHALL fail.

### Example: Second start
- **WHEN** the desktop client is started while it is already running
- **THEN** the new process hands over and exits successfully

## Closing the desktop window keeps CloudSync running
Closing the desktop client's main window SHALL hide it, not exit, and synchronisation SHALL continue.
The client SHALL exit only through the tray menu's exit command, or when it is shut down from outside, such as by SIGTERM or by Ctrl+C in a terminal.
A shutdown from outside SHALL end the client whether its window is shown, hidden or was never shown, and SHALL NOT hide the window to the tray instead.

### Example: Window closed
- **WHEN** the user closes the main window
- **THEN** the window hides and the client keeps running

### Example: Exit
- **WHEN** the user chooses exit from the tray menu
- **THEN** the client exits

### Example: Shut down from outside
- **WHEN** the client receives SIGTERM while its window is hidden in the tray
- **THEN** the client exits

## The desktop window reopens where it was
The desktop client SHALL remember its main window's monitor, position, size and maximised state, and SHALL open the window there each time it shows, including the first time after starting hidden in the tray.
It SHALL save them when the window hides to the tray and when the client exits, and SHALL place the window before it first shows, without waiting for the daemon.
A move, resize or maximise SHALL count once the window has rested for a fifth of a second.

A maximised window SHALL reopen maximised on the same monitor, and un-maximising it SHALL return it to its last normal position and size.
A minimised window SHALL reopen in its last normal or maximised state, never minimised.
The position SHALL be kept relative to the monitor, so the window follows a monitor that has moved in the desktop layout.

When the saved monitor is missing, or fewer than 100 logical pixels of the title bar would be on any monitor, the window SHALL open centred and fully visible on the primary monitor, at the saved size reduced to fit.
A window saved as maximised SHALL still open maximised: on its own monitor, or on the primary one when that is missing.
A window that hangs over the edge of a monitor but can still be dragged by its title bar SHALL be left where it was.

The placement SHALL be kept in `astardev-cloudsync/window-placement.json` under `$XDG_STATE_HOME`, or under `~/.local/state` when that is unset or not an absolute path.
With no saved placement, or one that cannot be read, the window SHALL open at its default size and position.
A failed read or save SHALL be logged and SHALL NOT stop the client.

### Example: Restart
- **WHEN** the user moves and resizes the window, exits from the tray menu and starts the client again
- **THEN** the window opens on the same monitor at the same position and size

### Example: Maximised on the second monitor
- **WHEN** the client exits while its window is maximised on the second monitor, and starts again
- **THEN** the window opens maximised on the second monitor

### Example: Monitor disconnected
- **WHEN** the client starts and the monitor its window was on is no longer connected
- **THEN** the window opens fully visible on the primary monitor

### Example: Corrupt file
- **WHEN** the client starts and the placement file cannot be read
- **THEN** the failure is logged and the window opens at its default size
