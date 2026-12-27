# Photo and file manager schedule runbook

How to run the wallpaper rotation and the daily memories notification while the photo and file manager is closed, on Fedora (GNOME or KDE Plasma) and Linux Mint (Cinnamon).

## What it installs

Two systemd user timers, each with a service that runs a headless verb of the photo and file manager and exits:

| Timer | Verb | Fires |
| --- | --- | --- |
| `astardev-photomanager-wallpaper.timer` | `AStarDev.PhotoAndFileManager wallpaper next` | Every `gcd(interval, 60)` minutes on the clock; the verb changes the wallpaper only once the interval has passed since the last change |
| `astardev-photomanager-memories.timer` | `AStarDev.PhotoAndFileManager memories notify` | Daily at the notification time |

Both timers have `Persistent=true`, so a run missed while the laptop slept or was off happens once when it wakes or the user logs in.
The units are written to `$XDG_CONFIG_HOME/systemd/user/` (normally `~/.config/systemd/user/`).
`ExecStart` is the absolute path of the photo and file manager that installed them, or `dotnet` and its assembly when it was started with `dotnet AStarDev.PhotoAndFileManager.dll`.
When the photo and file manager was started with `DOTNET_ROOT` set, the services get the same `DOTNET_ROOT`.
Install again after moving or republishing the photo and file manager to another folder.

## Install and remove

- Wallpaper tab: **Also run while the app is closed** installs the wallpaper timer; **Stop running while the app is closed** removes it.
- Memories tab, beside the notification time: the same two buttons for the memories timer.

Install writes the units, then runs `systemctl --user daemon-reload` and `systemctl --user enable --now <timer>`.
Remove runs `systemctl --user disable --now <timer>`, deletes both units and runs `systemctl --user daemon-reload`.
Changing the wallpaper interval or the notification time rewrites an installed timer and restarts it.

The verbs read the same settings as the app: switching the rotation or the notification off in the app stops them doing anything, without removing the timer.
With the app open as well, the wallpaper still changes once per interval (the last change time is kept in the photo index as `Wallpaper:LastChangedUtc`),
and the memories are notified once a day (the day is claimed in the photo index before the notification shows).
**Next wallpaper** always changes it.

## Desktop session environment

`qdbus-qt6` (KDE Plasma: asks plasmashell for its screens and sets a photo on each), `gsettings` (other desktops) and `notify-send` need the session's `XDG_CURRENT_DESKTOP`, a display (`WAYLAND_DISPLAY` or `DISPLAY`) and `DBUS_SESSION_BUS_ADDRESS`.
systemd itself sets `DBUS_SESSION_BUS_ADDRESS` for user services when the user bus is at `/run/user/<uid>/bus` (`dbus-broker` on Fedora, `dbus-user-session` on Mint).
GNOME's and Plasma's sessions import the rest into the systemd user manager at login; on Mint, Cinnamon's X session runs `dbus-update-activation-environment --systemd --all` from `/etc/X11/Xsession.d/`.
The timers are wanted by `timers.target`, not `graphical-session.target`, because Cinnamon never starts `graphical-session.target`.
A timer catching up at login can fire before the session has imported its environment; the verb then exits with code 75 and `RestartForceExitStatus=75` runs it again a minute later.
The memories service has `KillMode=process`, so the photo and file manager a notification click opens is not stopped when the verb exits.

Check what the user manager has: `systemctl --user show-environment | grep -E 'XDG_CURRENT_DESKTOP|DISPLAY|DBUS'`.

## Exit codes

- `0`: done, or nothing to do (switched off, not due yet, already notified today, no photo fits).
- `1`: failed; the reason is in the journal.
- `75`: the desktop session is not ready yet; systemd retries in a minute.

## Verify after a reboot

1. Install both timers from the app, close the app, reboot and log in.
2. List the timers and their last and next runs:
   `systemctl --user list-timers 'astardev-photomanager-*'`
3. Read each run's log:
   `journalctl --user -u astardev-photomanager-wallpaper.service -b` and `journalctl --user -u astardev-photomanager-memories.service -b`
   Look for `The Wallpaper run finished: changed` (event 144) or `The Memories run finished: NotClicked`; event 143 means it waited for the session.
4. Check the units: `systemd-analyze --user verify ~/.config/systemd/user/astardev-photomanager-*`
5. Run a verb by hand: `systemctl --user start astardev-photomanager-wallpaper.service`.
