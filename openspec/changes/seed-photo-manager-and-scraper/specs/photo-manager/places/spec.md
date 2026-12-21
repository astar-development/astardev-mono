# Spec Delta

## Purpose

Defines how the photo manager names where a photo was taken, offline, and keeps CloudSync's `Place` category in step with each photo's country and town.

## ADDED Requirements

### Requirement: Offline place names
A photo's GPS position SHALL be named offline from GeoNames' towns of 5,000 people or more embedded in the app: the largest town within 10 km of the position, so a district or suburb gives way to its city, else the nearest town in the one-degree cells around the position.
The place SHALL give the town, its region and its country in English.
A position with no town in the cells around it, such as at sea, SHALL have no place.
No position SHALL be sent anywhere to name it.

#### Scenario: Suburb
- **WHEN** a photo is taken in a suburb 6 km from a city centre
- **THEN** its town is the city

#### Scenario: At sea
- **WHEN** a photo's position is far from any town
- **THEN** it has no town, region or country

### Requirement: Place tags in CloudSync
Every `PhotoIndex:SyncInterval`, each photo whose country or town differs from what was last sent SHALL be sent to CloudSync as terms of the `Place` category, 200 photos per command.
A place no longer true SHALL be removed with `UntagFilesByPath` first, then the new one added with `TagFilesByPath`.
A photo CloudSync does not know yet SHALL stay pending; when CloudSync refuses or is down, the run SHALL stop and the next interval try again.

#### Scenario: Position corrected
- **WHEN** a photo's town changes from Nerja to Málaga
- **THEN** `Nerja` is removed from it in CloudSync and `Málaga` added

#### Scenario: Daemon down
- **WHEN** the daemon is down at a run
- **THEN** nothing is marked sent and the next interval tries again
