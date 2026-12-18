## ADDED Requirements

### Requirement: Listed and uploaded items carry the provider content hash when it has one
A provider SHALL report, with every file it lists, reports in a delta or returns from an upload, the content hash it holds for that file, in the text it gives it (for OneDrive, the base64 `quickXorHash`).
It SHALL report no hash for a folder or when it holds none for the file.
CloudSync SHALL store the reported hash as the content fingerprint of the remote observation.

#### Scenario: OneDrive sends a hash
- **WHEN** Graph returns a file with `file.hashes.quickXorHash`
- **THEN** the listed item carries that hash

#### Scenario: OneDrive sends no hash
- **WHEN** Graph returns a file without `quickXorHash`, or returns a folder
- **THEN** the listed item carries no hash

#### Scenario: Remote observation keeps the hash
- **WHEN** a listed item with a hash is indexed
- **THEN** its remote snapshot holds that hash as its fingerprint

#### Scenario: Identical trees at bootstrap
- **GIVEN** the fake provider and the local folder hold the same files at the same paths, with no baseline
- **WHEN** the first plan runs in Merge, Download or Upload mode
- **THEN** no transfer and no conflict is queued
