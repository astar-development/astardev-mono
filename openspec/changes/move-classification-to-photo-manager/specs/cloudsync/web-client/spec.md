# Spec Delta

## ADDED Requirements

### Requirement: Browser downloads and links
The web client SHALL supply every platform contract the shared view models need: exports are downloaded by the browser, and help links open in a new tab.

#### Scenario: Export
- **WHEN** the user exports from a web page
- **THEN** the browser downloads the file

## REMOVED Requirements

### Requirement: Web platform adapters
**Reason**: Its import upload served only the vocabulary import, which moves to the photo manager.
**Migration**: Downloads and help links continue under "Browser downloads and links"; import a vocabulary in the photo manager.

### Requirement: Web thumbnails
**Reason**: Only the Search page showed thumbnails, and search moves to the photo manager.
**Migration**: Use the photo manager to browse and search photos.
