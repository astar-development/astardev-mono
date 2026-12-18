# cloudsync/sync-state Specification

## Purpose

Defines the state CloudSync keeps for every synchronised item: a stable identity separate from its path, a known baseline both sides were last reconciled to, and the local and remote observations measured against it.

## Requirements

### Requirement: Item identity is independent of path
CloudSync SHALL give every logical file an identity that does not change when the file's path changes.
A rename or move on either side SHALL keep the same item, not create a new one.

#### Scenario: Remote move keeps the item
- **GIVEN** a synchronised file at `Reports/Q1.xlsx`
- **WHEN** the provider reports the same provider item at `Archive/Q1.xlsx`
- **THEN** CloudSync treats it as the same item at a new path

#### Scenario: Proven local move keeps the item
- **GIVEN** a synchronised file at `Reports/Q1.xlsx`
- **WHEN** the file disappears locally and rename detection proves a new local file at `Archive/Q1.xlsx` is the same file
- **THEN** CloudSync treats it as the same item at a new path, not as a delete and a create

### Requirement: Known baseline is the last reconciled state
CloudSync SHALL keep, per item, a known baseline: the path, size, modified time and, when available, provider content version and content fingerprint that both sides were last reconciled to.
Every change SHALL be measured against this baseline, never by comparing local and remote alone.

#### Scenario: Never-reconciled item has no baseline
- **WHEN** an item has never been reconciled
- **THEN** it has no baseline and only creation can be decided for it

#### Scenario: Changes measured against baseline
- **GIVEN** an item whose local and remote observations differ from each other
- **WHEN** the local observation still matches the baseline
- **THEN** only the remote side counts as changed

### Requirement: Baseline advances only after success
CloudSync SHALL record a new baseline for an item only after the operations that carry out its decision have succeeded.
A failed run SHALL leave the previous baseline in place.

#### Scenario: Failed operation keeps old baseline
- **GIVEN** an item with a baseline and a planned upload
- **WHEN** the upload fails
- **THEN** the baseline is unchanged

#### Scenario: Successful operation records new baseline
- **GIVEN** an item with a planned download
- **WHEN** the download succeeds
- **THEN** the baseline becomes the downloaded state at the item's path

#### Scenario: Stored work whose commit fails runs again
- **WHEN** an operation succeeds but its new baseline cannot be stored
- **THEN** the operation is treated as a transient failure and runs again

### Requirement: Unobserved local side is not a deletion
When the local disk has never been observed for an item, CloudSync SHALL treat the missing local observation as not yet looked at and SHALL take no action on the item.
Only a recorded local deletion SHALL count as a local delete.

#### Scenario: Known item not yet scanned locally
- **GIVEN** an item with a baseline and a remote observation
- **WHEN** the local disk has never been observed for that item
- **THEN** no operation is planned for it

### Requirement: Local-only files join the remote item at their path
A local file with no provider item SHALL be tracked as local-only.
When a remote item exists at the same path, or a remotely renamed item's baseline sits at that path, the local file SHALL join that item, so one file never yields both an upload and a download.

#### Scenario: New local file at a remote item's path
- **GIVEN** a remote item at `Docs/a.txt` and a local-only file at `Docs/a.txt`
- **WHEN** state is built
- **THEN** one item exists with both observations

#### Scenario: Local file with no remote counterpart
- **WHEN** a local file exists at a path no remote item or baseline uses
- **THEN** it is a local-only item with no remote observation
