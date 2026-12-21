# Spec Delta

## Purpose

Defines how the photo manager groups photos into events and trips, where home is, the events screen, and the user's corrections that later runs respect.

## ADDED Requirements

### Requirement: Grouping into events
Photos with a timeline date SHALL be grouped into events across all accounts, sorted by when they were taken.
A new event SHALL start after a gap of more than `Events:GapHours` (3 hours by default), or when a photo with a location is more than `Events:JumpKilometres` (50 km by default) from the event's last photo with a location, however short the gap.
Copies of one photo SHALL count once.

#### Scenario: Day out
- **WHEN** photos are taken every half hour from 10:00 to 16:00 in one town
- **THEN** they form one event

#### Scenario: Long gap
- **WHEN** two photos are taken four hours apart
- **THEN** they are in different events

### Requirement: When events are worked out
Events SHALL be worked out in the background while the metadata worker is idle, whenever a photo is new, its date changed or photos were removed.
Each run SHALL regroup the whole library and keep the id of every event that keeps most of its photos, so names and covers are not lost.

#### Scenario: New photo joins
- **WHEN** a new photo is taken an hour after a named event's last photo
- **THEN** it joins the event and the event keeps its name

### Requirement: Trips
A trip SHALL be a run of consecutive events further than `Trips:AwayKilometres` (100 km by default) from home, over at least one night, with no event at home between them.
An event without a location SHALL neither break a run nor start one.
A trip SHALL be named after its places from the offline place names: its town and country in one country, or its main towns, most photos first, across several.

#### Scenario: Weekend away
- **WHEN** events on Saturday and Sunday are 300 km from home with none at home between them
- **THEN** they form one trip

### Requirement: Home
Home SHALL be the place the user set in Settings, else proposed as the centre of the ten-kilometre cell where photos were taken on the most days.
Setting or clearing home SHALL work the trips out again.

#### Scenario: No home set
- **WHEN** the user has not set home
- **THEN** Settings shows the proposed home and trips use it

### Requirement: Events screen
The events screen SHALL list trips and events newest first, filtered by year, trips only and account, each with its cover, its name or else its places and dates, and its photo count.
Opening one SHALL show its photos oldest first; a trip SHALL show the photos of all its events.

#### Scenario: Trips only
- **WHEN** the user ticks trips only
- **THEN** single events are not listed

### Requirement: Corrections
The user SHALL name an event or trip (a blank name goes back to its places and dates), make a photo an event's cover, split an event before a photo, merge ticked events into the earliest of them, and mark an event not an event.
Each correction SHALL be kept and the events worked out again at once.
A chosen cover SHALL be kept while the photo stays in the event.

#### Scenario: Merge
- **WHEN** the user merges two ticked events
- **THEN** they become the earlier one, keeping its name

### Requirement: Pinned photos
A merge, split or not-an-event mark SHALL pin the photos involved, so later runs leave them where the user put them.
An event marked not an event SHALL leave the events screen and trips, and its photos SHALL stay out of other events.

#### Scenario: Split
- **WHEN** the user splits a holiday event before the first photo of the second day
- **THEN** that photo and every later one form a new event, and later runs keep the split
