# Proposal

## Why

CloudSync does not start at login without manual setup (issue #787).
The daemon's systemd user unit is installed by hand from `deploy/systemd/README.md`, and the desktop client has no autostart at all.

## What Changes

- A "Start CloudSync when I log in" option, off by default, in Settings > General and on the onboarding review step of the desktop client.
- On: CloudSync writes the daemon's systemd user unit, with the daemon's resolved absolute path under `$XDG_DATA_HOME/astardev-cloudsync/`, into `$XDG_CONFIG_HOME/systemd/user` and enables it.
  It also writes an XDG autostart entry into `$XDG_CONFIG_HOME/autostart` that starts the desktop client in the tray.
- When the daemon is not published there, the option explains the publish step and writes nothing.
- Off: CloudSync disables and deletes the unit and deletes the autostart entry, and only files it wrote itself.
- The desktop client accepts `--tray`, which starts it with the window hidden in the tray.
- KDE Plasma 6 on Fedora only; GNOME and Cinnamon are out of scope.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `cloudsync/onboarding-and-settings`: the start-at-login option, in Settings and onboarding.
- `cloudsync/notifications-and-tray`: starting the desktop client in the tray.

## Impact

- `AStarDev.CloudSync.UI`: a login-startup installer and view model, the Settings and onboarding views, and the `--tray` start.
- `AStarDev.CloudSync.Presentation`: new en-GB and es-ES texts.
- No daemon, IPC or web client change.
