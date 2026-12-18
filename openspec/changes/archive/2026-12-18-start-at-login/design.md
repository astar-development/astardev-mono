# Design

## Context

The daemon runs as a systemd user service from `deploy/systemd/astardev-cloudsync.service`, which expects it published to `~/.local/share/astardev-cloudsync/` and uses `%h`.
The photo manager already installs systemd user units from the app: `ScheduleInstaller` writes them to `$XDG_CONFIG_HOME/systemd/user` (else `~/.config/systemd/user`) and runs `systemctl --user` through a fakeable runner with an argument list.

## Goals / Non-Goals

**Goals:**

- One option that makes both the daemon and the desktop client start at login on KDE Plasma 6.
- Never write, enable, disable or delete a unit or autostart entry CloudSync did not write.

**Non-Goals:**

- GNOME and Cinnamon.
- The web client: it has no tray, and onboarding, the tray and desktop notifications stay desktop-only.
- Publishing the daemon from the app.

## Decisions

- **The desktop client writes the files, not the daemon.**
  The option must work while the daemon is not running, which is exactly when it is needed, and the client already owns the desktop integration (tray, notifications).
  Asking the daemon over IPC was rejected: a stopped daemon could not turn the option on.
  The installer and its view model live in `AStarDev.CloudSync.UI`, so Presentation stays free of file system and process work and the web client gains nothing it cannot use.
- **State is read from disk, not stored as a setting.**
  The option shows on when both CloudSync's unit and its autostart entry exist, so a file deleted by hand shows as off instead of a stale setting.
- **CloudSync marks its own files.**
  Each file starts with a comment line naming CloudSync's option; only a file starting with it counts as CloudSync's.
  Turning the option off leaves a hand-installed unit or entry of the same name untouched, and turning it on refuses to overwrite one, saying which file is in the way.
- **Enable, not enable --now; disable, not disable --now.**
  The option is about the next login; starting a second daemon next to the running one, or stopping the daemon the client is talking to, is not wanted.
- **Absolute daemon path.**
  The unit runs `/usr/bin/env dotnet` with the quoted absolute path of `AStarDev.CloudSync.Daemon.dll` under `$XDG_DATA_HOME/astardev-cloudsync/` (else `~/.local/share/astardev-cloudsync/`), so a custom `XDG_DATA_HOME` works.
- **The autostart entry runs the running client's own command with `--tray`.**
  That is its executable, or `dotnet` and its assembly when it runs as `dotnet AStarDev.CloudSync.UI.dll`, as the photo manager does.
- **Applied at once.** The option is a file-system change, not a daemon setting, so the check box applies it straight away rather than waiting for Settings' Save.

## Risks / Trade-offs

- [The client moves after the option is turned on] → the autostart entry points at the old path; turning the option off and on again rewrites it.
- [`dotnet` is not on the user service PATH] → as today with the hand-installed unit, `deploy/systemd/README.md` explains the drop-in.
