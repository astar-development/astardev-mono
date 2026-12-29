# Onboarding and settings

Defines how a user sets CloudSync up and changes it later: the first-run journey from welcome to the first synchronisation, choosing the folders and files to sync, and the settings the user can change, all without CloudSync moving data before the user has confirmed what it will do.

## First run
The desktop client SHALL show onboarding on first run, when the daemon reports no account; it SHALL stay hidden when an account exists or the daemon cannot be asked.
Skipping onboarding SHALL close it without sending anything to the daemon.

### Example: No account
- **WHEN** the client starts and the daemon has no account
- **THEN** onboarding is shown

### Example: Skipped
- **WHEN** the user skips onboarding
- **THEN** it closes and nothing is sent

## Onboarding steps
Onboarding SHALL follow the steps welcome, connect provider, select sync scopes, review configuration, then initial synchronisation.
The user SHALL NOT leave the connect step before an account is connected, nor the scope step without at least one scope and a local folder; going back SHALL move one step and never before welcome.
Nothing SHALL be confirmed before the review step, and synchronisation SHALL NOT start until the review is confirmed.

### Example: No scope chosen
- **WHEN** the user tries to continue from the scope step with no folder or file ticked
- **THEN** the step does not advance

### Example: Before review
- **WHEN** the user has not yet confirmed the review
- **THEN** no sync job is created

## Review before syncing
The review step SHALL summarise the provider, the local folder, the chosen scopes and the drive's information from the daemon, showing unknown for values the daemon cannot give.
If the daemon rejects the job, the review SHALL stay open with the reason.
The synchronisation step SHALL show progress, or only the count when the total is unknown.

### Example: Job rejected
- **WHEN** the daemon rejects the job on confirmation
- **THEN** the review stays open and says why

## Choosing folders and files to sync
The folder tree SHALL list the top of the drive first and load a folder's children, folders first and then files, when it is expanded, a page at a time, with a row that loads the next page in its place.
Ticking a folder SHALL select it and its descendants; a parent of a selected folder SHALL show as partly selected; a child SHALL be excludable from an inherited selection.
Ticking a file SHALL select that file alone; a file inside a selected folder SHALL be excludable in the same way as a child folder.
A listing failure SHALL show an error row and be retried when the folder is expanded again.

### Example: Partial parent
- **WHEN** a folder deep in the tree is selected
- **THEN** its ancestors show as partly selected

### Example: Single file
- **WHEN** the user expands a folder that is not selected and ticks one file in it
- **THEN** only that file is selected and the folder shows as partly selected

### Example: Exclusion
- **WHEN** the user unticks a child of a selected folder
- **THEN** the child is excluded and the parent stays selected

## Creating and changing a sync job's folders and files
Until an account has a sync job, ticking folders or files and giving a local folder SHALL offer to create the job with the chosen mode and every ticked folder and file, for the chosen account.
Once the job exists, each tick SHALL add or remove that scope at once, even when ticks follow each other quickly.
When the daemon rejects a change, the client SHALL show the reason and reload the stored selection.

### Example: Job exists
- **WHEN** the user ticks a folder of an account that already has a job
- **THEN** the scope is added straight away

### Example: Rejected change
- **WHEN** the daemon rejects a scope change
- **THEN** the reason is shown and the stored selection is reloaded

## Settings categories
Settings SHALL have six categories, General, Providers, Synchronisation, Appearance, Notifications and Advanced, starting on General and showing only the selected category.
The Providers category SHALL open the Providers screen, and Advanced SHALL open the advanced screens.
Settings SHALL load their values from the daemon and keep the defaults, saying why, when it cannot be reached.
When loads overlap, such as on opening the screen while the first load is running, the latest one SHALL be shown and no error raised for the others.

### Example: Daemon unreachable
- **WHEN** settings open and the daemon cannot be reached
- **THEN** the defaults are shown with the reason

## What settings change
The user SHALL be able to change the theme, the language, which notifications to show, which accounts' folder-scanned notifications to mute, the audit retention (90 days by default) and the telemetry retention (7 days by default).
A value the daemon rejects SHALL be shown with the daemon's message and nothing applied.

### Example: Retention rejected
- **WHEN** the daemon rejects a new audit retention
- **THEN** its message is shown and nothing is applied

## Operation limits
The user SHALL be able to change how many operations each account runs at once, and the extra operations shared between accounts.
A value SHALL snap to an allowed one, and one the daemon refuses SHALL return to the stored value with the reason.

### Example: Concurrency refused
- **WHEN** the daemon refuses a new concurrency for an account
- **THEN** the slider returns to the stored value and the reason is shown

## Stopping or restarting the daemon
Settings SHALL let the user stop or restart the daemon only after confirming; nothing SHALL be sent until confirmed, and the daemon's reason SHALL be shown if it declines.

### Example: Stop confirmed
- **WHEN** the user confirms stopping the daemon
- **THEN** the stop request is sent

## Start at login option
The desktop client SHALL offer an option to start CloudSync at login, off by default, in Settings' General category and on the onboarding review step.
The option SHALL show on only while both CloudSync's daemon unit and its autostart entry exist.
It SHALL be supported on KDE Plasma 6; the web client SHALL NOT offer it.

### Example: Default
- **WHEN** CloudSync has written neither file
- **THEN** the option shows off

## Turning start at login on
Turning the option on SHALL write the daemon's systemd user unit into `$XDG_CONFIG_HOME/systemd/user` (else `~/.config/systemd/user`), reload systemd and enable the unit without starting it.
The unit SHALL run the daemon by its resolved absolute path under `$XDG_DATA_HOME/astardev-cloudsync/` (else `~/.local/share/astardev-cloudsync/`).
It SHALL also write an XDG autostart entry into `$XDG_CONFIG_HOME/autostart` (else `~/.config/autostart`) that starts the desktop client in the tray.

### Example: Turned on
- **WHEN** the user turns the option on and the daemon is published
- **THEN** the unit and the autostart entry are written under the user's configuration folder and the unit is enabled

## Start at login needs the published daemon
When the daemon is not published under `$XDG_DATA_HOME/astardev-cloudsync/`, turning the option on SHALL explain the publish step and write and enable nothing.

### Example: Daemon not published
- **WHEN** the user turns the option on and the daemon is not published
- **THEN** the publish step is explained and nothing is written or enabled

## Turning start at login off
Turning the option off SHALL disable and delete CloudSync's unit, reload systemd and delete CloudSync's autostart entry, without stopping the running daemon.

### Example: Turned off
- **WHEN** the user turns the option off
- **THEN** CloudSync's unit is disabled and deleted and its autostart entry is deleted

## Start at login touches only CloudSync's files
CloudSync SHALL never overwrite, enable, disable or delete a unit or autostart entry it did not write.
When such a file blocks turning the option on, CloudSync SHALL say which file is in the way and write and enable nothing.

### Example: Turned off beside a foreign entry
- **GIVEN** an autostart entry CloudSync did not write sits next to its own
- **WHEN** the user turns the option off
- **THEN** only CloudSync's own unit and entry are removed

### Example: Hand-installed unit
- **GIVEN** a unit of the same name that CloudSync did not write
- **WHEN** the user turns the option on or off
- **THEN** that unit is neither changed, enabled, disabled nor deleted
