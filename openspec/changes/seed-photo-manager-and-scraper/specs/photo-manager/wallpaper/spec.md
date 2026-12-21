# Spec Delta

## Purpose

Defines the photo manager's rotating desktop wallpaper: its settings, how photos are chosen per screen, how the wallpaper is set on each supported desktop, and the copies it keeps.

## ADDED Requirements

### Requirement: Settings
The wallpaper rotation SHALL be off by default; once on it SHALL change every 30 minutes, with no photo again within 7 days.
The Wallpaper tab SHALL set it on or off, the interval (1 to 1,440 minutes) and the repeat days (0 to 365), saved as they change in the photo index under `Wallpaper:` keys.

#### Scenario: Switched on
- **WHEN** the user switches the rotation on without changing anything else
- **THEN** the wallpaper changes every 30 minutes

### Requirement: Excluded folders
The user SHALL tick folders never to use, in a tree of the folders that hold photos topped by the deepest folder they all share, each folder counting its own photos and those below it.
A folder below an excluded one SHALL show ticked and be locked.
Excluded folders SHALL be saved without blanks, duplicates or trailing slashes, sorted.

#### Scenario: Exclude a parent
- **WHEN** the user ticks `Pictures/Work`
- **THEN** its subfolders show ticked and cannot be changed, and none of their photos is used

### Requirement: Choosing photos
Photos SHALL come from the memory picker's sources and exclusions, landscape as displayed, at least the screen's size as displayed, outside the excluded folders, and not set as wallpaper within the repeat window.
The memories' own repeat window SHALL not apply.
A screen no photo fits SHALL keep its wallpaper.

#### Scenario: Portrait photo
- **WHEN** the only candidate is taller than wide as displayed
- **THEN** it is not used and the wallpaper is unchanged

### Requirement: Screens
On KDE Plasma each screen SHALL get its own photo, picked for that screen's size, never the same photo twice in one change; Plasma SHALL be asked for its screens on every change.
Elsewhere one photo SHALL cover every screen, at least the largest screen the app last saw (1920 × 1080 until it has seen one).

#### Scenario: Two screens on Plasma
- **WHEN** Plasma reports a 4K and a 1080p screen
- **THEN** each gets a different photo at least its own size

### Requirement: Setting the wallpaper
The desktop SHALL be found from `XDG_CURRENT_DESKTOP`, ignoring case.
KDE Plasma SHALL be set through a Plasma script over D-Bus (`qdbus-qt6`), each copy on its own screen in every activity, zoomed to cover it.
GNOME and desktops built on it SHALL be set through `gsettings` on `org.gnome.desktop.background`, light and dark pictures; Cinnamon through `gsettings` on `org.cinnamon.desktop.background`.
On any other desktop nothing SHALL be run.

#### Scenario: Unsupported desktop
- **WHEN** `XDG_CURRENT_DESKTOP` names an unknown desktop
- **THEN** nothing is run and the reason is the unsupported desktop

### Requirement: Wallpaper copies
Programs SHALL be run with an argument list, never through a shell.
An upright JPEG copy per screen SHALL be written to `$XDG_DATA_HOME/astardev-photomanager/wallpaper/` under a new name each time.
Only this change's and the previous change's copies SHALL be kept.

#### Scenario: Third change
- **WHEN** the wallpaper changes a third time
- **THEN** the first change's copies are deleted

### Requirement: When it changes
Next wallpaper SHALL always change it.
While the app is open and the rotation is on, it SHALL check once a minute and change the wallpaper once the interval has passed since the last change, give or take a minute.
The last change time SHALL be kept in the photo index, so the app and a headless run never change it twice in one interval.
The Wallpaper tab SHALL show the photos last set, one per screen, which open in the shared viewer.

#### Scenario: Headless run changed it
- **WHEN** a timer run changed the wallpaper 10 minutes ago and the interval is 30 minutes
- **THEN** the open app does not change it for another 20 minutes
