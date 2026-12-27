# photo-manager/file-index Specification

## Purpose

Defines which of CloudSync's files the photo manager indexes, how it keeps up with changes, and which screens show files that are not photos or videos.

## Requirements

### Requirement: Every synced file is indexed
The photo manager SHALL index every file CloudSync lists, of every account, and record whether it is a photo, a video or another file.
It SHALL learn about files only through CloudSync's file listing and SHALL NOT open CloudSync's database.

#### Scenario: Document synced
- **WHEN** CloudSync lists a PDF
- **THEN** it is indexed as another file

#### Scenario: Upgrade
- **WHEN** a photo manager that indexed only photos and videos is upgraded
- **THEN** it lists every file once and keeps what it knew about each photo

### Requirement: Photo screens show photos and videos only
Photo, timeline, map, people, event, album, memory, wallpaper, clean-up and similar-photo screens and their background work SHALL leave out files that are neither photos nor videos.
Search, statistics, classification and exact duplicates SHALL cover every file.

#### Scenario: Document on the timeline
- **WHEN** the index holds a PDF
- **THEN** the timeline does not show it and no photo processing reads it

### Requirement: The index works without CloudSync
Search, statistics, classification and tags SHALL work from the photo manager's own database while CloudSync is stopped.

#### Scenario: CloudSync stopped
- **WHEN** the user searches while CloudSync is stopped
- **THEN** the results come from the index as last synced
