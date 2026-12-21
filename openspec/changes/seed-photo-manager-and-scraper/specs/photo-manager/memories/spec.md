# Spec Delta

## Purpose

Defines the photo manager's memories: how photos are picked to rediscover, the day's memories view the app opens on, and the daily memories notification shown whether the app is open or closed.

## ADDED Requirements

### Requirement: Memory sources
Photos SHALL be picked from three sources by weight: on this day in an earlier year (3), favourites (2) and forgotten photos, taken and not shown for at least 365 days (1).
On this day SHALL widen to 3 days either side when the day has fewer than 5 photos, and SHALL include trips of earlier years under way on this day or within those days.
The settings SHALL be read from the photo index under `Memories:` keys, with these defaults when none are saved.

#### Scenario: Thin day
- **WHEN** only 2 photos were taken on this day in earlier years
- **THEN** photos from 3 days either side count as on this day

### Requirement: Photos never picked
A photo SHALL never be picked when it is not on disk, in a folder named Screenshots (any case), marked never show, under 1 megapixel or of unknown size, in one of CloudSync's Document, Pdf, Spreadsheet, Presentation or Code categories, or shown within the last 30 days.
Only one photo of a set of exact copies, similar photos or a burst SHALL be picked.

#### Scenario: Never show
- **WHEN** the user marked a photo never show
- **THEN** it is never picked for memories

#### Scenario: Burst
- **WHEN** five shots of a burst were taken on this day years ago
- **THEN** at most one of them is picked

### Requirement: The day's memories
The memories view SHALL show 24 photos picked for today, on this day grouped by year (newest year first), then favourites and forgotten photos.
The selection SHALL stay the same all day, as the draw is seeded from the local date; Refresh SHALL ask for another.
Photos shown SHALL be recorded as shown, so they are not picked again within 30 days, without changing today's selection.

#### Scenario: Reopen later today
- **WHEN** the user closes and reopens the memories later the same day
- **THEN** the same photos show

### Requirement: Memory headings
Each heading SHALL name the most common place among its photos: the CloudSync place tag, else the town nearest the photo's GPS position.
A photo SHALL open in the shared viewer, where it can be starred or hidden.

#### Scenario: Holiday year
- **WHEN** most of a year's memories carry the place tag `Málaga`
- **THEN** the year's heading names Málaga

### Requirement: Notification settings
The memories notification SHALL be on by default from 09:00 local time.
It SHALL be switched on or off and its time set on the Notifications tab, saved as they change in the photo index under `MemoriesNotification:` keys.

#### Scenario: Switched off
- **WHEN** the user switches the notification off
- **THEN** no memories notification is shown, by the app or a timer

### Requirement: Daily notification
Once a day, at or after the chosen time, the notification SHALL show through `notify-send` how many on this day photos today's selection holds and from which years, such as "On this day: 23 photos from 2014, 2018 and 2021".
When today's selection has no on this day photo, nothing SHALL be shown.
While open the app SHALL check once a minute; a click within 12 hours SHALL show the memories.

#### Scenario: Only favourites today
- **WHEN** today's selection has favourites but no on this day photos
- **THEN** no notification is shown and the day counts as notified

### Requirement: Once a day
The day SHALL be claimed in one statement before the notification shows, so the app and a headless run never both notify the same day.
The day SHALL count as notified even when nothing was shown or showing failed.

#### Scenario: App and timer both running
- **WHEN** the app is open and the memories timer fires at 09:00
- **THEN** exactly one notification is shown
