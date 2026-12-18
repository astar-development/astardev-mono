## ADDED Requirements

### Requirement: Starting in the tray
The desktop client SHALL start with its window hidden in the tray when started with `--tray`, as the start-at-login autostart entry does, and SHALL show the window from the tray menu or a second start as usual.

#### Scenario: Started at login
- **WHEN** the desktop client starts with `--tray`
- **THEN** the tray icon appears and the window stays hidden
