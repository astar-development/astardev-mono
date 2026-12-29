# Window and tray

Defines how the photo and file manager's main window closes to the system tray and reopens where it was.

## Closing the window keeps the app running
Closing the main window SHALL hide it, not exit.
The tray icon SHALL offer Show and Quit, and a click on the icon SHALL show the window; only Quit, or the app being shut down from outside, SHALL end the app.

### Example: Window closed
- **WHEN** the user closes the main window
- **THEN** the window hides and the app keeps running

### Example: Quit
- **WHEN** the user chooses Quit from the tray menu
- **THEN** the app exits

## A click on the memories notification shows the window
A click on the memories notification that the running app showed SHALL show the window on the memories, as the tray's Show does, whether the window was hidden in the tray, minimised or behind other windows.
A notification that is dismissed or not clicked SHALL leave the window as it is.

### Example: Clicked while in the tray
- **WHEN** the window is hidden in the tray and the user clicks the memories notification
- **THEN** the window opens on the memories, where it last was

### Example: Dismissed
- **WHEN** the window is hidden in the tray and the user dismisses the memories notification
- **THEN** the window stays hidden

## The window reopens where it was
The app SHALL remember its main window's monitor, position, size and maximised state, and SHALL open the window there each time it shows, also when it is opened on the memories, such as from a memories notification.
It SHALL save them when the window hides to the tray and when the app exits, and SHALL place the window before it first shows.
A move, resize or maximise SHALL count once the window has rested for a fifth of a second.

A maximised window SHALL reopen maximised on the same monitor, and un-maximising it SHALL return it to its last normal position and size.
A minimised window SHALL reopen in its last normal or maximised state, never minimised.
The position SHALL be kept relative to the monitor, so the window follows a monitor that has moved in the desktop layout.

When the saved monitor is missing, or fewer than 100 logical pixels of the title bar would be on any monitor, the window SHALL open centred and fully visible on the primary monitor, at the saved size reduced to fit.
A window saved as maximised SHALL still open maximised: on its own monitor, or on the primary one when that is missing.
A window that hangs over the edge of a monitor but can still be dragged by its title bar SHALL be left where it was.

The placement SHALL be kept in `astardev-photomanager/window-placement.json` under `$XDG_STATE_HOME`, or under `~/.local/state` when that is unset or not an absolute path, and never in the photo index database.
With no saved placement, or one that cannot be read, the window SHALL open at 1200x820.
A failed read or save SHALL be logged and SHALL NOT stop the app.
A headless run, such as `wallpaper next` or `memories notify`, SHALL NOT read or write the placement.

### Example: Restart
- **WHEN** the user moves and resizes the window, chooses Quit from the tray menu and starts the app again
- **THEN** the window opens on the same monitor at the same position and size

### Example: Maximised on the second monitor
- **WHEN** the app exits while its window is maximised on the second monitor, and starts again
- **THEN** the window opens maximised on the second monitor

### Example: Monitor disconnected
- **WHEN** the app starts and the monitor its window was on is no longer connected
- **THEN** the window opens fully visible on the primary monitor

### Example: Corrupt file
- **WHEN** the app starts and the placement file cannot be read
- **THEN** the failure is logged and the window opens at 1200x820

### Example: Headless run
- **WHEN** a timer runs `wallpaper next`
- **THEN** the placement file is neither read nor written
