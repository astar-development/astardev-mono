# Spec Delta

## Purpose

Defines the photo manager's clean-up review: finding screenshots, blurry or badly exposed shots and large videos, the thresholds the user adjusts, keeping or listing files, and exporting the removal list.
Nothing is ever moved or deleted.

## ADDED Requirements

### Requirement: Screenshots
A photo SHALL be a screenshot by the first rule that fires, in order:
its file name says so, in the languages the apps are used in and the common phone and desktop systems;
it is in a screenshots folder;
it is a PNG with no camera details at a common screen size, either way round;
the AI tagger tagged it `screenshot`.

#### Scenario: Spanish screenshot
- **WHEN** a file is named `Captura de pantalla 2026-01-01.png`
- **THEN** it is a screenshot by its name

#### Scenario: Camera PNG
- **WHEN** a 1920 by 1080 PNG records a camera make
- **THEN** the screen size rule does not fire

### Requirement: Screenshot checks
Photos SHALL be checked for screenshots in the background once the metadata worker is idle.
A photo SHALL be checked again when the file changes or its AI tags are scored or reviewed.

#### Scenario: Tagged later
- **WHEN** the AI tagger later tags a photo `screenshot`
- **THEN** the photo is checked again and listed as a screenshot

### Requirement: Blur and exposure scores
Once its perceptual hash is done, each photo SHALL be scored in the background for sharpness (the variance of the Laplacian of its grey levels, upright at 1,024 pixels) and for the shares of nearly black (grey 16 or less) and nearly white (grey 240 or more) pixels.
A photo that could not be hashed SHALL be skipped with the same reason; a changed file SHALL be scored again.

#### Scenario: Lens cap shot
- **WHEN** a photo is almost entirely black
- **THEN** its nearly black share is close to 1

### Requirement: Clutter tabs
The review SHALL have one tab each for screenshots, blurry or badly exposed shots, and large videos, each largest first, 60 per page, with how many files it lists and their size together.
A file SHALL be listed under one tab: a video under large videos, else a screenshot under screenshots, else under blurry.
Each file SHALL show why it is listed.

#### Scenario: Blurry screenshot
- **WHEN** a screenshot is also blurry
- **THEN** it is listed under screenshots only

### Requirement: Clutter thresholds
A photo SHALL be blurry when its sharpness is below the threshold (40 to start), and badly exposed when at least the threshold share (90% to start) is nearly black or nearly white.
A video SHALL be large when it is at least the size threshold (500 MB to start) or at least the bytes-per-minute threshold (300 MB per minute to start).
Changing a threshold SHALL refresh the tab.

#### Scenario: Raise the sharpness threshold
- **WHEN** the user raises the sharpness threshold from 40 to 80
- **THEN** the blurry tab refreshes and lists more photos

### Requirement: Keeping and listing
The user SHALL tick files and keep them, so they are not clutter and stay off every tab and the list for good, or put them on or take them off the removal list.
The decisions SHALL be kept in the photo index by item id.

#### Scenario: Keep
- **WHEN** the user keeps a ticked screenshot
- **THEN** it leaves the tab and stays out after a refresh

### Requirement: Removal list
The removal list SHALL name every listed file on every tab, with its kind and reason under the thresholds given, in the duplicate review's CSV or JSON format.
Its totals SHALL show before the user is asked where to save it; cancelling the dialog SHALL save nothing and keep the list ready.

#### Scenario: Export
- **WHEN** the user reads the removal list with 12 files listed
- **THEN** it shows 12 files and their bytes and waits for a save location
