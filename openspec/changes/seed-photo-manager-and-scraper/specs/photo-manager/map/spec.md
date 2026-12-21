# Spec Delta

## Purpose

Defines the photo manager's map: photos placed by their GPS position over OpenStreetMap, clustering, picking photos by cluster or box, filters, and the tile cache.

## ADDED Requirements

### Requirement: Photos on the map
Every photo the filters let through that has a GPS position SHALL show on the map as clustered markers with their counts, over OpenStreetMap tiles.
Clusters SHALL be worked out again whenever the map zooms, on a square grid in Web Mercator metres, so the cells look the same size at any latitude.
The map SHALL say how many of the filtered photos have no GPS position, so an empty area is not mistaken for one without photos.

#### Scenario: Zoom in
- **WHEN** the user zooms in on a cluster
- **THEN** it splits into smaller clusters

### Requirement: Listing photos from the map
A click on a cluster SHALL list its photos beside the map, newest first, 200 per page; Shift and a drag SHALL list the photos in the box drawn, edges included.
The listed photos SHALL open in the shared viewer.

#### Scenario: Box
- **WHEN** the user Shift-drags a box around a city
- **THEN** the photos taken in the box are listed newest first

### Requirement: Filters
The map SHALL filter by when photos were taken (first and last day, whole), account and favourites only.
Refresh SHALL apply the filters and close the open cluster or box.

#### Scenario: Year filter
- **WHEN** the user filters to 2019 and refreshes
- **THEN** only photos taken in 2019 show and the open list closes

### Requirement: Tiles and privacy
Only the tiles of the area in view SHALL be requested from OpenStreetMap, with the app's own user agent; no photo data SHALL leave the machine.
Tiles SHALL be cached in `$XDG_CACHE_HOME/astardev-photomanager/tiles`, and on opening the map the tiles stored longest ago SHALL be deleted until the folder is within `Map:TileCacheBytes` (500 MiB by default).

#### Scenario: Place seen before
- **WHEN** the user returns to a place already viewed
- **THEN** its tiles come from the cache without asking OpenStreetMap
