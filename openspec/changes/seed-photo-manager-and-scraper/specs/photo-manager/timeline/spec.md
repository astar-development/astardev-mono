# Spec Delta

## Purpose

Defines the photo manager's timeline: which photos are on it and when, zooming between years, months and days, jumping, filters, undated photos and dates the user sets.

## ADDED Requirements

### Requirement: Timeline date
A photo's timeline date SHALL be the date the user set when there is one, else its date taken when read from the photo and on or after 1 January 1990.
Dates SHALL be wall-clock time, so a photo stays on the day it was taken wherever that was.
A photo with only an estimated date, dated before 1990 or after today, or not read yet SHALL be undated and not on the timeline.

#### Scenario: Estimated date
- **WHEN** a photo's date comes from its modified time
- **THEN** it is listed as undated

#### Scenario: 1985 date
- **WHEN** a photo records 1985 as its date taken
- **THEN** it is listed as undated

### Requirement: Zoom levels
The timeline SHALL zoom between years, months and days.
At day level, photos SHALL page in newest first, 200 per page, under day headers giving the date, the photo count and the names of events that day.
Zoomed out, each year or month SHALL show its newest photo as cover with its photo count.
Zooming into a year SHALL show its months with its newest month in view; zooming into a month SHALL start the days at the month's end.
A scrubber down the side SHALL list every year with its months.

#### Scenario: Open a month
- **WHEN** the user opens June 2019
- **THEN** the days list starts at 30 June 2019 and goes back

### Requirement: Jump
The user SHALL jump to a date, or to a year or month on the scrubber; the days SHALL start from the end of that date and go back.

#### Scenario: Jump to a date
- **WHEN** the user jumps to 14 June 2019
- **THEN** the first day shown is the newest day on or before 14 June 2019

### Requirement: Filters
The timeline SHALL filter by account, favourites only, leaving out photos marked never show, and a town, region or country typed or picked from those photos were taken in.
Refresh SHALL apply filter changes and start the days from the newest photo.

#### Scenario: Place filter
- **WHEN** the user filters by `Spain`
- **THEN** only photos whose town, region or country is Spain are counted and listed

### Requirement: Undated photos and set dates
The undated photos SHALL be listed apart under one header, with their count on the button that shows them.
The user SHALL set a date on the picked photos, or on the photo opened last when none is picked, keeping each one's time of day, and SHALL clear a set date the same way.
A set date SHALL be kept in the photo index only, never written to the file, and SHALL survive the metadata being read again.

#### Scenario: Set a date
- **WHEN** the user sets 2 May 2015 on three undated photos
- **THEN** they move onto the timeline on 2 May 2015 and their files are unchanged
