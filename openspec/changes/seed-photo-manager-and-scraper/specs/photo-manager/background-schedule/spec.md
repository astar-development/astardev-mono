# Spec Delta

## Purpose

Defines how the photo manager changes the wallpaper and notifies the day's memories while it is closed: the headless verbs, their exit codes, and the systemd user timers it installs and removes.
The runbook `docs/runbooks/photomanager-schedule.md` gives the manual checks.

## ADDED Requirements

### Requirement: Headless verbs
Started with exactly `wallpaper next` or `memories notify`, the photo manager SHALL open no window, do the work once and exit.
`wallpaper next` SHALL change the wallpaper only when the rotation is on and its interval has passed since the last change, by any run or the app.
`memories notify` SHALL show the day's notification when due, and on a click start the photo manager on the memories with `--show memories`, reusing one already open.
Both SHALL read the same settings as the app.

#### Scenario: Rotation off
- **WHEN** `wallpaper next` runs with the rotation switched off
- **THEN** nothing changes and the exit code is 0

### Requirement: Exit codes
The exit code SHALL be 0 when done or there was nothing to do, and 1 when the work failed, the reason logged.
It SHALL be 75 when the desktop session has not yet shared `XDG_CURRENT_DESKTOP`, a display (`WAYLAND_DISPLAY` or `DISPLAY`) and `DBUS_SESSION_BUS_ADDRESS`.

#### Scenario: Session not ready
- **WHEN** a timer catches up at login before the session shared its display
- **THEN** the verb exits 75

### Requirement: Timer units
Each job SHALL have a `Type=exec` user service running its verb and a timer with `Persistent=true`, wanted by `timers.target`, so a run missed while the laptop slept happens once on waking.
The service SHALL retry a minute later on exit code 75 (`RestartForceExitStatus=75`).
The wallpaper timer SHALL fire every `gcd(interval, 60)` minutes on the clock; the memories timer daily at the notification time, local time.

#### Scenario: 45-minute interval
- **WHEN** the wallpaper interval is 45 minutes
- **THEN** the timer fires every 15 minutes on the clock

### Requirement: Unit contents
The memories service SHALL stop only the verb's own process, so a photo manager opened from a notification keeps running.
`ExecStart` SHALL be the absolute path of the running photo manager, or `dotnet` and its assembly, each word quoted with `%` and `$` doubled; the `DOTNET_ROOT` the app was started with SHALL be passed on.
Units SHALL be named `astardev-photomanager-wallpaper` and `astardev-photomanager-memories`, in `$XDG_CONFIG_HOME/systemd/user`, else `~/.config/systemd/user`.

#### Scenario: Started with dotnet
- **WHEN** the app was started as `dotnet AStarDev.PhotoManager.dll`
- **THEN** `ExecStart` runs `dotnet` with the assembly's absolute path

### Requirement: Install and remove
The Wallpaper tab and the Notifications tab SHALL each install and remove their job's timer and show whether it is installed.
Install SHALL write the units, reload systemd and enable and start the timer, or restart it when already installed; nothing SHALL be run when both files already hold the same units.
Remove SHALL stop and disable the timer, delete its units even when `systemctl` fails, and reload systemd.

#### Scenario: Remove with systemctl failing
- **WHEN** `systemctl --user disable` fails during remove
- **THEN** the unit files are still deleted

### Requirement: Updating installed timers
Changing the wallpaper interval or the notification time SHALL rewrite an installed timer and restart it.
`systemctl --user` SHALL be run with an argument list, never a shell.
A failure SHALL be shown on the tab.

#### Scenario: Change the notification time
- **WHEN** the memories timer is installed and the user changes the time to 08:00
- **THEN** the timer is rewritten to fire daily at 08:00 and restarted
