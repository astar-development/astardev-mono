# Spec Delta

## Purpose

Defines the Wallhaven scraper's window and desktop integration: its pages and navigation, the gallery of the run's saves, the backdrop and accent colour, the tray, single instance, remembered window preferences, localisation and telemetry.

## ADDED Requirements

### Requirement: Pages
The main window SHALL show a navigation rail of Run, Categories, Tags and Settings, with Run selected on start.
Run SHALL hold Run and Cancel, the mode toggles, the status, the counts, the rate-limit indicator and the gallery; Categories the search categories; Tags the tag flag editor; Settings the remaining settings with Save, Import and Export.

#### Scenario: Start
- **WHEN** the scraper opens
- **THEN** the Run page is shown

### Requirement: Gallery
The Run page SHALL show the wallpapers saved this run, newest first, at most 16, decoded from the saved files; nothing SHALL be fetched from Wallhaven for them.
A save whose thumbnail decodes late SHALL still land in save order.
A new run SHALL clear the gallery; it SHALL stay after the run ends.

#### Scenario: Seventeenth save
- **WHEN** a run saves its seventeenth wallpaper
- **THEN** it shows first and the oldest tile is dropped

### Requirement: Gallery controls
The tile width SHALL be chosen with a slider from 120 to 600 pixels, 240 by default, never wider than a quarter of the gallery less a margin, and remembered between runs of the app.
A switch, or pressing T or Shift+T outside a text box, SHALL show or hide the gallery and the backdrop together.

#### Scenario: Typing T
- **WHEN** the user types `t` in a text box
- **THEN** the letter is typed and the gallery stays as it was

### Requirement: Backdrop and accent
The latest save SHALL become the window's blurred background, and the accent colour SHALL be taken from it, kept readable on the dark theme.
An image too grey to have a hue SHALL give no accent, so the theme's own accent shows.
A new run SHALL clear the backdrop and accent.

#### Scenario: Grey wallpaper
- **WHEN** the latest save is nearly black and white
- **THEN** the theme's own accent is used

### Requirement: UI preferences file
Window preferences SHALL be kept in `ui-preferences.json` beside the database, never in the configuration, so import and export leave them alone.
A missing, unreadable or invalid file SHALL give the defaults; a change SHALL be written half a second after the last one.

#### Scenario: Corrupt file
- **WHEN** the preferences file is not valid JSON
- **THEN** the gallery uses the default tile width

### Requirement: Tray and single instance
Closing the window SHALL hide it to the tray; only Quit on the tray menu SHALL end the app.
The tray icon SHALL offer Show and Quit, and a click on it SHALL show the window.
Only one scraper SHALL run per user: a second launch SHALL show the running one and exit.

#### Scenario: Second launch
- **WHEN** the scraper is launched while it already runs hidden in the tray
- **THEN** the running window shows and the new process exits

### Requirement: Localisation and telemetry
Every user-visible text SHALL come from the localisation catalogue, in en-GB and es-ES, using the current UI culture and falling back to en-GB.
Logs SHALL be exported over OTLP to the `OpenTelemetry:OtlpEndpoint` setting under the service name `astardev-wallhaven-scraper`.

#### Scenario: Missing Spanish text
- **WHEN** the UI culture is es-ES and a key has no Spanish text
- **THEN** the English text is shown
