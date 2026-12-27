# photo-manager/duplicate-removal Specification

## Purpose

Defines how the photo manager removes chosen byte-identical copies safely: what may be chosen, the checks before anything moves, and what the user is told afterwards.

## Requirements

### Requirement: Choosing copies to remove
For a set of exact duplicates the user SHALL be able to choose copies to remove, never every copy of the set and never a copy that another set keeps.
Similar and burst sets SHALL offer no removal.
Only copies on this machine SHALL be offered for removal, and at least one kept copy SHALL be on this machine.

#### Scenario: Every copy chosen
- **WHEN** the user chooses all but one copy of a set
- **THEN** the last one cannot be chosen

#### Scenario: Copy another set keeps
- **WHEN** a set of similar photos or a burst keeps a copy
- **THEN** it cannot be chosen, and the reason is shown

#### Scenario: Online-only copy
- **WHEN** a file is stored only online, so CloudSync gives no hash for it
- **THEN** it is in no set, and the screen says how many such files there are and that they cannot be removed

#### Scenario: Copy gone from this machine
- **WHEN** a listed copy, or the copy to keep, is no longer on this machine
- **THEN** no copy that depends on it can be chosen, and the reason is shown

### Requirement: Confirmation
Removal SHALL need a confirmation that says how many files and how much space, and that CloudSync will delete them from the cloud too.
A cancelled confirmation SHALL remove nothing.

#### Scenario: Cancelled
- **WHEN** the user cancels the confirmation
- **THEN** no file is moved

### Requirement: Checks before moving anything
Before a set's copies are moved, each chosen copy SHALL be compared byte for byte with a kept copy on disk.
When any differs, is missing, is a link or is the kept copy itself under another path, nothing in that set SHALL be moved.

#### Scenario: Copy changed
- **WHEN** a chosen copy changed after the set was listed
- **THEN** nothing in that set is moved and the reason is shown

### Requirement: Moving to the trash
Copies SHALL be moved to the desktop trash, never deleted for good, and a file SHALL count as removed only once it is gone from its folder.
A failure SHALL NOT stop the other files, and the result of each SHALL be shown.
Where the system offers no trash, removal SHALL be disabled with the reason.

#### Scenario: Removed
- **WHEN** the user confirms removing chosen copies
- **THEN** they are in the trash, the kept copies are untouched, and the result is shown

#### Scenario: One fails
- **WHEN** one of three files cannot be moved to the trash
- **THEN** the other two are moved and the failure is shown with its reason
