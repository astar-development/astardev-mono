# cloudsync/notifications-and-tray Specification

## Purpose

Defines how CloudSync reaches users when its window is not in view: which daemon events notify, how often, what a notification says and where it leads, and, for the desktop client, the tray icon's states, conflict badge and menu.

## Requirements

### Requirement: Notification categories and preferences
Every notification SHALL belong to one category: informational, progress, warning, conflict, error or critical.
By default conflicts and errors SHALL notify and completions SHALL NOT; the user's saved preferences SHALL decide thereafter.
Routine success SHALL never notify.

#### Scenario: Defaults
- **WHEN** no preference has been saved
- **THEN** a conflict notifies and a completed scope does not

#### Scenario: Routine success
- **WHEN** an activity changes in a routine, healthy way
- **THEN** no notification is shown

### Requirement: Repeated events are aggregated
Repeated events about the same subject within 5 minutes SHALL produce one notification; events about different subjects SHALL NOT be merged.
The client SHALL keep the newest 100 notifications, oldest first, for its in-app list.

#### Scenario: Repeat within the window
- **WHEN** the same event about the same subject repeats within 5 minutes
- **THEN** only one notification is shown

#### Scenario: After the window
- **WHEN** it repeats after the window has passed
- **THEN** it notifies again

### Requirement: What the daemon's events notify
The client SHALL notify once for each conflict detected, linking to that conflict; once when a job starts needing the user; once per account whose sign-in expired, until it signs in again; and when a job's initial crawl completes.
A scope SHALL notify when it completes, not while it progresses, naming its account and folder or "the whole drive", and only the first of every ten completed scopes SHALL notify; a muted account SHALL stay quiet and its completions SHALL NOT be counted.

#### Scenario: Conflict detected
- **WHEN** the daemon announces a conflict
- **THEN** one notification is shown with a link to that conflict

#### Scenario: Many scopes complete
- **WHEN** twelve scopes complete
- **THEN** the first and the eleventh notify

#### Scenario: Expired sign-in
- **WHEN** an account's sign-in expires and stays expired across several reports
- **THEN** one notification is shown for it

### Requirement: Notifications say what happened and what to do
Each notification SHALL state what happened and what to do next.
On the desktop, a notification SHALL be shown through the desktop notifier with a localised title, body, urgency and open action; clicking it SHALL open its target and dismissing it SHALL open nothing.

#### Scenario: Clicked
- **WHEN** the user clicks a conflict notification
- **THEN** the client opens that conflict

#### Scenario: Dismissed
- **WHEN** the notification closes unclicked
- **THEN** nothing opens

### Requirement: Tray icon states
The desktop tray icon SHALL show the trust level with a different icon shape, text and tooltip for each level.
It SHALL start healthy with no badge, show a badge with the number of waiting conflicts and follow conflicts as they are detected and resolved, and word the tooltip with the conflict count only when there are conflicts.

#### Scenario: Conflicts waiting
- **WHEN** two conflicts are waiting
- **THEN** the tray shows a badge and its tooltip mentions two conflicts

#### Scenario: Shape, not only colour
- **WHEN** the trust level changes
- **THEN** the icon's shape changes as well as its colour

### Requirement: Tray menu
The desktop tray menu SHALL open the dashboard, open settings, open the conflicts screen, pause and resume sync, and exit.
Only pause SHALL be enabled while syncing, only resume while the daemon reports a pause, and neither while the state is unknown or the link is down.
When the daemon declines a pause or resume, or cannot be reached, the user SHALL be told each time; a resume that left sync no longer paused but was declined in part SHALL be reported as partial.

#### Scenario: Paused
- **WHEN** the daemon reports sync paused
- **THEN** the menu shows paused and enables only resume

#### Scenario: Daemon unreachable
- **WHEN** the user picks pause and the daemon cannot be reached
- **THEN** the user is told

### Requirement: Partial resume points at the restart control
A partial resume SHALL tell the user to restart the daemon from Settings > Advanced to start the remaining jobs, and SHALL NOT send them to a screen without a restart control.

#### Scenario: Partial resume
- **WHEN** the user picks resume and the daemon resumes sync but declines some jobs
- **THEN** the user is told sync only partly resumed and pointed at Settings > Advanced > Restart daemon

### Requirement: Starting in the tray
The desktop client SHALL start with its window hidden in the tray when started with `--tray`, as the start-at-login autostart entry does, and SHALL show the window from the tray menu or a second start as usual.

#### Scenario: Started at login
- **WHEN** the desktop client starts with `--tray`
- **THEN** the tray icon appears and the window stays hidden
