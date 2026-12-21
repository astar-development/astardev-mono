# Spec Delta

## Purpose

Defines browsing photos in the photo manager: the photo grid, the full-size viewer and slideshow every photo screen shares, thumbnails and their cache, and the user's favourites and "never show" marks.

## ADDED Requirements

### Requirement: Photo grid
The Photos tab SHALL list the indexed photos newest taken first, the item id breaking ties, undated photos last, 200 per page, loading the next page as the grid scrolls within a screen of its end.
Only tiles in view SHALL exist; each SHALL load its thumbnail when it comes into view and cancel it when it leaves.
A favourites view SHALL list only the starred photos in the same order.
A photo without a thumbnail SHALL show a placeholder.

#### Scenario: Scrolling
- **WHEN** the user scrolls to within a screen of the last loaded photo
- **THEN** the next 200 photos load

### Requirement: Viewer
Opening a photo SHALL show it upright at up to 2,048 pixels on its longer side with its details: date taken, size, dimensions, camera, location, account and path.
The arrow keys SHALL step through the screen's list, loading more when the end is reached.
A photo that cannot be decoded SHALL show a placeholder.

#### Scenario: End of the loaded list
- **WHEN** the viewer steps past the last loaded photo and more remain
- **THEN** the next page loads and the viewer moves on

### Requirement: Slideshow and folder
The viewer SHALL offer a slideshow that moves on every 5 seconds and stops by itself after the last photo.
The viewer SHALL open a photo's folder in the desktop's file manager with `xdg-open`.

#### Scenario: Slideshow end
- **WHEN** the slideshow reaches the last photo of the list
- **THEN** it stops by itself

### Requirement: Rendering photos
Photos SHALL be decoded and turned upright by their EXIF orientation.
A file the decoder cannot read, such as HEIC or RAW, SHALL fall back to the JPEG preview embedded in its EXIF.
A video's thumbnail SHALL be a frame from it (see `photo-manager/videos`).

#### Scenario: HEIC on Linux
- **WHEN** a HEIC photo with an embedded preview is shown
- **THEN** its preview is shown upright

### Requirement: Thumbnail cache
Thumbnails SHALL be WebP files, at most 256 pixels on the longer side, in `$XDG_CACHE_HOME/astardev-photomanager/thumbs`, one per photo version named after its item id and local hash, so a changed photo gets a new thumbnail.
At most 2 SHALL be made at once, off the UI thread.
When the folder grows past `PhotoIndex:ThumbnailCacheBytes` (2 GiB by default) the least recently used thumbnails SHALL be deleted.

#### Scenario: Cache full
- **WHEN** the thumbnails pass the cap
- **THEN** the least recently used are deleted until the folder is within it

### Requirement: Favourites and never show
From a tile or the viewer the user SHALL star a photo, or mark it never to be shown as wallpaper or in memories, and undo either.
Marks SHALL be kept in the photo index by CloudSync's item id, so they survive the file moving, being renamed, or the sync dropping and re-adding the photo.

#### Scenario: Moved photo
- **WHEN** a starred photo is moved to another folder in CloudSync
- **THEN** it is still starred
