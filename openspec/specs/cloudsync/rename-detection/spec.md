# cloudsync/rename-detection Specification

## Purpose

Defines when CloudSync treats a path change as a rename of the same item rather than a delete plus a create, preferring a missed rename over a false one because a false rename corrupts state tracking.

## Requirements

### Requirement: Moves and renames are the same
CloudSync SHALL treat a change of file name and a change of folder the same way: both are a rename of the item to a new path.

#### Scenario: Name change
- **WHEN** `report.docx` becomes `report-final.docx` with the same identity
- **THEN** it is a rename

#### Scenario: Folder change
- **WHEN** `reports/report.docx` becomes `archive/report.docx` with the same identity
- **THEN** it is a rename

### Requirement: Remote renames follow the provider item id
A remote item SHALL be identified by its provider item id alone.
When the provider reports a known item id at a new path, it SHALL be a rename, with no content evidence required, even if every path segment changed.

#### Scenario: Provider id unchanged, path changed
- **GIVEN** a known item with provider id `777` at `foo/report.docx`
- **WHEN** the provider reports id `777` at `bar/report.docx`
- **THEN** the remote side is renamed to `bar/report.docx`

### Requirement: Local rename by filesystem identity
A known file missing locally and a new local file SHALL be paired as a rename when both have the same filesystem identity and the same size.
An equal identity with a different size SHALL NOT pair, because the filesystem may reuse an identity for other content.

#### Scenario: Same identity and size
- **WHEN** a known file with identity `ABC` disappears from `foo/report.docx` and a new file with identity `ABC` and the same size appears at `archive/report.docx`
- **THEN** it is a local rename to `archive/report.docx`

#### Scenario: Reused identity with other content
- **WHEN** the new file has the same identity but a different size
- **THEN** no rename is detected

### Requirement: Local rename by content
When a known missing file and a new local file were not paired by identity and at least one of them has no filesystem identity, they SHALL be paired when their content fingerprints are equal, their sizes are equal and their modified times differ by less than 1 ms.
Two files with known, different identities SHALL never be paired by content.

#### Scenario: No identity, matching content
- **WHEN** the new file has no filesystem identity and matches the missing file's fingerprint, size and modified time
- **THEN** it is a local rename

#### Scenario: Different identities, matching content
- **WHEN** both files have filesystem identities that differ, and their content matches
- **THEN** no rename is detected

#### Scenario: No fingerprint
- **WHEN** either file has no content fingerprint and identity does not pair them
- **THEN** no rename is detected

### Requirement: Only unique pairings are renames
A pairing SHALL be a rename only when the missing file has exactly one matching new file and that new file matches exactly one missing file.
Any other case SHALL leave the delete and the create as they are.

#### Scenario: Two candidates for one missing file
- **WHEN** two new local files both match one missing file
- **THEN** no rename is detected and both stay creates

#### Scenario: One new file matches two missing files
- **WHEN** one new local file matches two missing files
- **THEN** no rename is detected

### Requirement: Timing alone never proves a rename
A delete followed closely in time by a create SHALL NOT be treated as a rename unless identity or content evidence proves it.

#### Scenario: Delete then create of unrelated content
- **WHEN** a file is deleted and another file with a different fingerprint is created a moment later
- **THEN** no rename is detected
