# Sync scopes

Defines which remote folders and files a sync job covers: the folders and single files the user selects or excludes, how overlapping selections decide coverage, and the guarantee that CloudSync never uploads or locally deletes anything outside every scope.

## Nothing is synchronised without a scope
A sync job SHALL synchronise only the folders and files selected as its scopes.
A job with no scope SHALL queue no operation.

### Example: Job without scope
- **WHEN** a job has no scope
- **THEN** no operation is queued for it

## Scopes include or exclude folders
A scope SHALL name a remote folder and cover it and everything below it.
An excluded scope SHALL leave that folder and its descendants out of a selected ancestor, and the drive root SHALL cover the whole drive.

### Example: Included folder
- **WHEN** `Documents` is a scope
- **THEN** `Documents` and everything below it is covered, and nothing else

### Example: Whole path segments only
- **WHEN** `Docs` is a scope
- **THEN** `Docs2` is not covered, and `docs` is not covered because names are case-sensitive

### Example: Excluded child
- **WHEN** `Documents` is included and `Documents/Archive` is excluded
- **THEN** `Documents/Archive` and its subtree are not covered and the rest of `Documents` is

## A scope can be a single file
A scope SHALL also be able to name one remote file, and SHALL then cover that file and nothing beside it, whether or not the folder that holds it is synchronised.
An excluded file SHALL be left out of a selected folder.

### Example: File in a folder that is not synchronised
- **GIVEN** `Documents` is not a scope
- **WHEN** `Documents/report.pdf` is a scope
- **THEN** `Documents/report.pdf` is downloaded and kept in sync both ways, and no other file in `Documents` is

### Example: Excluded file
- **WHEN** `Documents` is included and `Documents/draft.docx` is excluded
- **THEN** every file in `Documents` but `draft.docx` is covered

## A single-file scope follows its file
When the remote renames or moves a file that is a scope, included or excluded, the scope and the local file SHALL move with it.
When the remote file is deleted and another is created at the same path, the scope SHALL follow the new file.
A selected file renamed or moved locally leaves its scope, so it SHALL count as a local delete, as for a file moved out of a selected folder; the renamed local copy SHALL stay on disk.

### Example: Remote rename
- **GIVEN** `Documents/report.pdf` is a scope
- **WHEN** the remote moves it to `Archive/final.pdf`
- **THEN** the local file moves to `Archive/final.pdf`, is not downloaded again and stays covered

### Example: Replaced file
- **WHEN** the remote file is replaced by one with a new id at the same path
- **THEN** the new file is synchronised, and later changes to it are too

### Example: Local rename
- **WHEN** the user renames the local file to `Documents/final.pdf`
- **THEN** the remote file is deleted and `Documents/final.pdf` stays on disk, unsynchronised

## The most specific scope decides
When scopes overlap, the scope with the longest matching path SHALL decide whether a path is covered, so a more specific include re-enables a subtree inside an exclusion.

### Example: Include inside an exclusion
- **WHEN** `Documents` is included, `Documents/Archive` excluded and `Documents/Archive/2026` included
- **THEN** `Documents/Archive/2026` is covered

## Nothing outside every scope is uploaded or deleted locally
CloudSync SHALL never upload a local file, or delete a local file, whose path no scope covers.
A scope whose path is unknown SHALL cover nothing.

### Example: Local file outside scopes
- **WHEN** a new local file sits outside every scope
- **THEN** no upload is queued for it

### Example: Scope removed
- **WHEN** a scope is removed
- **THEN** no delete is planned for files that were in it

## Deselecting keeps files and drops queued work
Excluding or removing a scope SHALL NOT delete already-synchronised local files.
Pending operations inside the deselected subtree SHALL be discarded; other pending operations SHALL stay.
The baseline staged for a discarded operation SHALL be discarded with it.

### Example: Deselect a folder
- **GIVEN** pending operations inside and outside `Documents/Archive`
- **WHEN** `Documents/Archive` is deselected
- **THEN** only the operations inside it are discarded and its local files stay on disk

## Scopes persist
Scopes, their paths and their exclusions SHALL survive a daemon restart.
An excluded folder SHALL stay excluded after a folder above it is renamed.

### Example: Restart
- **WHEN** the daemon restarts
- **THEN** every job has the same scopes, paths and exclusions as before

### Example: Parent renamed
- **GIVEN** `Documents/Archive` excluded
- **WHEN** the remote renames `Documents` to `Docs`
- **THEN** `Docs/Archive` is excluded
