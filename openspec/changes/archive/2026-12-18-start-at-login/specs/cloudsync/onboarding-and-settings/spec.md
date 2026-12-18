## ADDED Requirements

### Requirement: Start at login option
The desktop client SHALL offer an option to start CloudSync at login, off by default, in Settings' General category and on the onboarding review step.
The option SHALL show on only while both CloudSync's daemon unit and its autostart entry exist.
It SHALL be supported on KDE Plasma 6; the web client SHALL NOT offer it.

#### Scenario: Default
- **WHEN** CloudSync has written neither file
- **THEN** the option shows off

### Requirement: Turning start at login on
Turning the option on SHALL write the daemon's systemd user unit into `$XDG_CONFIG_HOME/systemd/user` (else `~/.config/systemd/user`), reload systemd and enable the unit without starting it.
The unit SHALL run the daemon by its resolved absolute path under `$XDG_DATA_HOME/astardev-cloudsync/` (else `~/.local/share/astardev-cloudsync/`).
It SHALL also write an XDG autostart entry into `$XDG_CONFIG_HOME/autostart` (else `~/.config/autostart`) that starts the desktop client in the tray.

#### Scenario: Turned on
- **WHEN** the user turns the option on and the daemon is published
- **THEN** the unit and the autostart entry are written under the user's configuration folder and the unit is enabled


### Requirement: Start at login needs the published daemon
When the daemon is not published under `$XDG_DATA_HOME/astardev-cloudsync/`, turning the option on SHALL explain the publish step and write and enable nothing.

#### Scenario: Daemon not published
- **WHEN** the user turns the option on and the daemon is not published
- **THEN** the publish step is explained and nothing is written or enabled

### Requirement: Turning start at login off
Turning the option off SHALL disable and delete CloudSync's unit, reload systemd and delete CloudSync's autostart entry, without stopping the running daemon.

#### Scenario: Turned off
- **WHEN** the user turns the option off
- **THEN** CloudSync's unit is disabled and deleted and its autostart entry is deleted

### Requirement: Start at login touches only CloudSync's files
CloudSync SHALL never overwrite, enable, disable or delete a unit or autostart entry it did not write.
When such a file blocks turning the option on, CloudSync SHALL say which file is in the way and write and enable nothing.

#### Scenario: Turned off beside a foreign entry
- **GIVEN** an autostart entry CloudSync did not write sits next to its own
- **WHEN** the user turns the option off
- **THEN** only CloudSync's own unit and entry are removed

#### Scenario: Hand-installed unit
- **GIVEN** a unit of the same name that CloudSync did not write
- **WHEN** the user turns the option on or off
- **THEN** that unit is neither changed, enabled, disabled nor deleted
