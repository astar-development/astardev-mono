# Spec Delta

## Purpose

Defines photo search in the photo manager: searching through CloudSync's file search with CloudSync's filters, adding a date taken range only the photo index knows, and showing the results.

## ADDED Requirements

### Requirement: Search through CloudSync
Search SHALL use the daemon's `SearchFiles` with the same filters and matching as CloudSync's Search screen.
The filters SHALL be name words (every word in the file name, or its path when folders are included), term text (whole words unless matching inside words), one term per category, account, and images only (on by default).
Results SHALL show in CloudSync's order, 100 per page, with the number of matching files.

#### Scenario: Category term
- **WHEN** the user picks `beach` in the Scene category and searches
- **THEN** only files with the term `beach` are found

### Requirement: Date taken range
A date range SHALL keep only results whose indexed photo was taken in it.
Because CloudSync does not know the date taken, the search SHALL read on through CloudSync's pages, up to 10 at a time, until a page of results is filled.

#### Scenario: Sparse range
- **WHEN** only a few results of CloudSync's first pages fall in the range
- **THEN** further CloudSync pages are read until the page is filled or 10 were read

### Requirement: Results
Results SHALL show in the photo grid, open in the shared viewer and be starred from either.
The categories and accounts to choose from SHALL be read from the daemon, keeping the choices still listed.

#### Scenario: Star a result
- **WHEN** the user stars a search result
- **THEN** it shows as a favourite on every photo screen

### Requirement: Save as album
The current search SHALL be saved as an album: the name becomes a file name or folder rule, the dates a date range, the account an account rule and the first term picked a term rule; free term text has no rule.

#### Scenario: Save search
- **WHEN** the user saves a search for account A between 2018 and 2019 as an album
- **THEN** the album's rules hold account A and that date range
