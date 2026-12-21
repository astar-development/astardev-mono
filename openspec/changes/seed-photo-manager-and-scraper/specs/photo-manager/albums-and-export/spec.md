# Spec Delta

## Purpose

Defines the photo manager's albums (rules plus photos added or left out by hand), exporting photos to a folder or zip, and sharing them by email.

## ADDED Requirements

### Requirement: Album membership
An album SHALL hold the photos all its rules match, plus those added by hand, less those left out by hand.
A rule left empty SHALL match every photo; an album with no rule SHALL hold only the photos added by hand.
Membership SHALL be worked out when asked; each album's count SHALL be cached and counted again when the photo index changes.

#### Scenario: No rules
- **WHEN** an album has no rules and three photos added by hand
- **THEN** it holds exactly those three photos

#### Scenario: Left out by hand
- **WHEN** a photo matches every rule but was left out by hand
- **THEN** it is not in the album

### Requirement: Album rules
The rules SHALL be: taken on or after a day; taken on or before a day; taken on today's day and month; a town, region or country (whole, ignoring case); a named person's face in the photo; a CloudSync term; a CloudSync category;
starred only; text in the camera make or model; an account; at least a number of megapixels; leaving out screenshots and files on the clean-up list; text in the file name or folder; an event; a trip.

#### Scenario: Two rules
- **WHEN** an album has an account rule and a starred-only rule
- **THEN** it holds only the starred photos of that account

### Requirement: Albums screen
The albums screen SHALL list the albums by name with cover (newest photo) and count, edit an album's name and rules, create, rename and delete albums, and show the open album's photos newest first, 200 per page, in the shared viewer with its slideshow.
Deleting an album SHALL leave its photos untouched.
A search, the photos picked on the timeline or an open event or trip SHALL be saved as a new album and opened.

#### Scenario: Album from an event
- **WHEN** the user saves an open event as an album
- **THEN** the album has an event rule and follows later corrections to the event

### Requirement: Export options
The open album SHALL export to a chosen folder, as loose files or one zip.
Photos SHALL be exported as originals, or as JPEGs resized so the long edge is at most the size chosen (never enlarged) at the quality chosen (1 to 100, 90 by default).
Location and camera data SHALL be stripped by default, keeping only the orientation.

#### Scenario: Default export
- **WHEN** the user exports originals without changing the options
- **THEN** each file loses its location and camera data but keeps its orientation

### Requirement: Export names and folders
Files SHALL keep their names, or be renamed by when they were taken as `yyyy-MM-dd HH.mm.ss`; they SHALL keep their folders under the account root, or all go in one folder.

#### Scenario: Rename by date
- **WHEN** a photo taken at 14:05:09 on 2 May 2015 is exported renamed by date
- **THEN** it is named `2015-05-02 14.05.09` with its extension

### Requirement: Export safety
A name that clashes SHALL get ` (2)`, ` (3)` and so on; an existing file SHALL never be overwritten.
A photo that cannot be exported SHALL be skipped with why, and the rest SHALL carry on; the screen SHALL show progress and the skipped photos.
Cancel SHALL stop the export, remove a zip being written and keep loose files already written.

#### Scenario: Name clash
- **WHEN** two photos named `IMG_0001.jpg` are exported flattened
- **THEN** they are written as `IMG_0001.jpg` and `IMG_0001 (2).jpg`

### Requirement: Share by email
Share SHALL export the open album with the options chosen into a draft folder of its own and open the default email client with the files attached through `xdg-email`.
When the files total more than 20 MB the user SHALL be asked before the email client opens.

#### Scenario: Large draft
- **WHEN** the exported files total 35 MB
- **THEN** the screen warns and opens the email client only when the user sends anyway
