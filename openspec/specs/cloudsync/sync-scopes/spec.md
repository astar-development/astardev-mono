# cloudsync/sync-scopes Specification

## Purpose

Defines which remote folders a sync job covers: the folders the user selects or excludes, how overlapping selections decide coverage, and the guarantee that CloudSync never uploads or locally deletes anything outside every scope.

## Requirements

### Requirement: Nothing is synchronised without a scope
A sync job SHALL synchronise only the folders selected as its scopes.
A job with no scope SHALL queue no operation.

#### Scenario: Job without scope
- **WHEN** a job has no scope
- **THEN** no operation is queued for it

### Requirement: Scopes include or exclude folders
A scope SHALL name a remote folder and cover it and everything below it.
An excluded scope SHALL leave that folder and its descendants out of a selected ancestor, and the drive root SHALL cover the whole drive.

#### Scenario: Included folder
- **WHEN** `Documents` is a scope
- **THEN** `Documents` and everything below it is covered, and nothing else

#### Scenario: Whole path segments only
- **WHEN** `Docs` is a scope
- **THEN** `Docs2` is not covered, and `docs` is not covered because names are case-sensitive

#### Scenario: Excluded child
- **WHEN** `Documents` is included and `Documents/Archive` is excluded
- **THEN** `Documents/Archive` and its subtree are not covered and the rest of `Documents` is

### Requirement: The most specific scope decides
When scopes overlap, the scope with the longest matching path SHALL decide whether a path is covered, so a more specific include re-enables a subtree inside an exclusion.

#### Scenario: Include inside an exclusion
- **WHEN** `Documents` is included, `Documents/Archive` excluded and `Documents/Archive/2026` included
- **THEN** `Documents/Archive/2026` is covered

### Requirement: Nothing outside every scope is uploaded or deleted locally
CloudSync SHALL never upload a local file, or delete a local file, whose path no scope covers.
A scope whose path is unknown SHALL cover nothing.

#### Scenario: Local file outside scopes
- **WHEN** a new local file sits outside every scope
- **THEN** no upload is queued for it

#### Scenario: Scope removed
- **WHEN** a scope is removed
- **THEN** no delete is planned for files that were in it

### Requirement: Deselecting keeps files and drops queued work
Excluding or removing a scope SHALL NOT delete already-synchronised local files.
Pending operations inside the deselected subtree SHALL be discarded; other pending operations SHALL stay.

#### Scenario: Deselect a folder
- **GIVEN** pending operations inside and outside `Documents/Archive`
- **WHEN** `Documents/Archive` is deselected
- **THEN** only the operations inside it are discarded and its local files stay on disk

### Requirement: Scopes persist
Scopes, their paths and their exclusions SHALL survive a daemon restart.
An excluded folder SHALL stay excluded after a folder above it is renamed.

#### Scenario: Restart
- **WHEN** the daemon restarts
- **THEN** every job has the same scopes, paths and exclusions as before

#### Scenario: Parent renamed
- **GIVEN** `Documents/Archive` excluded
- **WHEN** the remote renames `Documents` to `Docs`
- **THEN** `Docs/Archive` is excluded
