# File index

Defines which of CloudSync's files the photo and file manager indexes, how it keeps up with changes, and which screens show files that are not photos or videos.

## Every synced file is indexed
The photo and file manager SHALL index every file CloudSync lists, of every account, and record whether it is a photo, a video or another file.
It SHALL learn about files only through CloudSync's file listing and SHALL NOT open CloudSync's database.

### Example: Document synced
- **WHEN** CloudSync lists a PDF
- **THEN** it is indexed as another file

### Example: Upgrade
- **WHEN** a photo and file manager that indexed only photos and videos is upgraded
- **THEN** it lists every file once and keeps what it knew about each photo

## Photo screens show photos and videos only
Photo, timeline, map, people, event, album, memory, wallpaper, clean-up and similar-photo screens and their background work SHALL leave out files that are neither photos nor videos.
Search, statistics, classification and exact duplicates SHALL cover every file.

### Example: Document on the timeline
- **WHEN** the index holds a PDF
- **THEN** the timeline does not show it and no photo processing reads it

## The index works without CloudSync
Search, statistics, classification and tags SHALL work from the photo and file manager's own database while CloudSync is stopped.

### Example: CloudSync stopped
- **WHEN** the user searches while CloudSync is stopped
- **THEN** the results come from the index as last synced
