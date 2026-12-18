# cloudsync/reconciliation Specification

## Purpose

Defines how CloudSync turns an item's baseline and its current local and remote observations into a decision: a safe set of actions, or a conflict for the user when no single safe outcome exists.

## Requirements

### Requirement: Reconciliation is deterministic
Reconciliation SHALL decide each item from its baseline and its current local and remote observations only.
The same inputs SHALL always produce the same decision, and reconciliation SHALL perform no I/O.

#### Scenario: Same state, same decision
- **WHEN** the same item state is reconciled twice
- **THEN** both decisions are equal

### Requirement: Local change detection
A local side SHALL count as renamed when its path differs from the baseline path.
It SHALL count as modified when both the baseline and the local observation have content fingerprints and they differ; otherwise, when the size differs or the modified time differs by 1 ms or more.
A missing local observation SHALL count as deleted.

#### Scenario: Fingerprints decide when both present
- **GIVEN** a baseline and local observation with equal fingerprints but different modified times
- **WHEN** the local side is compared to the baseline
- **THEN** the local side is not modified

#### Scenario: Size and time decide without fingerprints
- **GIVEN** a baseline with no fingerprint
- **WHEN** the local modified time differs from the baseline by less than 1 ms and the size is equal
- **THEN** the local side is not modified

### Requirement: Remote change detection
A remote side SHALL count as renamed when its path differs from the baseline path.
It SHALL count as modified when the baseline has a provider content version (ETag) and it differs from the remote one; otherwise, when the size differs or the modified time differs by 1 ms or more.
A missing remote observation SHALL count as deleted.

#### Scenario: ETag decides when recorded
- **GIVEN** a baseline with an ETag
- **WHEN** the remote ETag differs but size and modified time are equal
- **THEN** the remote side is modified

### Requirement: Unchanged item needs no action
When neither side changed relative to the baseline, the decision SHALL be no action.

#### Scenario: No changes
- **WHEN** baseline, local and remote all match
- **THEN** the decision is no action

### Requirement: A change on one side is applied to the other
When exactly one side changed, its changes SHALL be applied to the other side: a create becomes a create, a content change an update, a path change a rename and a delete a delete.
When one side both renamed and modified the item, the rename SHALL come before the content update.

#### Scenario: Local content change
- **WHEN** only the local content changed
- **THEN** the decision is to update the remote item

#### Scenario: Remote rename
- **WHEN** only the remote path changed from `Reports/Q1.xlsx` to `Archive/Q1.xlsx`
- **THEN** the decision is to rename the local item to `Archive/Q1.xlsx`

#### Scenario: Local delete
- **WHEN** the local item was deleted and the remote item is unchanged
- **THEN** the decision is to delete the remote item

#### Scenario: Remote delete
- **WHEN** the remote item was deleted and the local item is unchanged
- **THEN** the decision is to delete the local item

#### Scenario: Local rename and modify together
- **WHEN** only the local side changed, both its path and its content
- **THEN** the decision is to rename the remote item, then update its content

### Requirement: Creation without a baseline
An item with no baseline that exists on one side only SHALL be created on the other side.
When it exists on both sides, the decision SHALL be no action only when both paths match and both sides have equal content fingerprints; otherwise it SHALL be a conflict.

#### Scenario: Local create
- **WHEN** an item without baseline exists locally only
- **THEN** the decision is to create it remotely

#### Scenario: Remote create
- **WHEN** an item without baseline exists remotely only
- **THEN** the decision is to create it locally

#### Scenario: Same creation on both sides
- **WHEN** an item without baseline exists on both sides at the same path with equal fingerprints
- **THEN** the decision is no action

#### Scenario: Creation not provably the same
- **WHEN** an item without baseline exists on both sides and either fingerprint is missing or they differ
- **THEN** the decision is a create-create conflict

### Requirement: Both sides deleted needs no action
When both sides deleted the item, the decision SHALL be no action.

#### Scenario: Symmetric delete
- **WHEN** the item is missing on both sides and has a baseline
- **THEN** the decision is no action

### Requirement: Keep against delete is a conflict
When one side deleted the item and the other side renamed or modified it, the decision SHALL be a keep-delete conflict.

#### Scenario: Modify against delete
- **WHEN** the local content changed and the remote item was deleted
- **THEN** the decision is a keep-delete conflict

#### Scenario: Rename against delete
- **WHEN** the remote item was renamed and the local item was deleted
- **THEN** the decision is a keep-delete conflict

### Requirement: Competing content changes are a conflict
When both sides modified the content, the decision SHALL be a modify-modify conflict, whatever else changed.

#### Scenario: Concurrent modification
- **WHEN** local and remote content both differ from the baseline
- **THEN** the decision is a modify-modify conflict

### Requirement: Competing renames
When both sides renamed the item to the same path, the location SHALL need no action.
When they renamed it to different paths, the decision SHALL be a rename-rename conflict.

#### Scenario: Same rename on both sides
- **WHEN** both sides moved the item from `Foo` to `Bar`
- **THEN** no rename is needed

#### Scenario: Different renames
- **WHEN** the local side moved the item to `Bar` and the remote side to `Baz`
- **THEN** the decision is a rename-rename conflict

### Requirement: Rename against modify is merged
When one side only renamed the item and the other side only modified its content, the decision SHALL be a merge: the rename SHALL be applied to the side that kept the old path, and the content update to the side that kept the old content.

#### Scenario: Local rename, remote modify
- **WHEN** the local side moved the item and the remote side changed its content
- **THEN** the remote item is renamed to the local path and the local content is updated from the remote

#### Scenario: Remote rename, local modify
- **WHEN** the remote side moved the item and the local side changed its content
- **THEN** the local item is renamed to the remote path and the remote content is updated from the local

### Requirement: A conflict applies nothing
A conflict decision SHALL plan no operation for the item and SHALL record which pair of competing intents caused it: create-create, modify-modify, rename-rename or keep-delete.

#### Scenario: Conflict plans no operations
- **WHEN** an item's decision is a conflict
- **THEN** no upload, download, rename or delete is planned for it

### Requirement: One-way bootstrap for never-reconciled items
For a job whose bootstrap mode is Download or Upload, an item without baseline SHALL be decided by copying the authoritative side over the other when the item is missing there or differs.
An item that exists only on the non-authoritative side SHALL be left alone, and such a decision SHALL never be a conflict.
In Merge mode, normal reconciliation SHALL apply.

#### Scenario: Download mode, file only remote
- **WHEN** a Download job has an item without baseline that exists only remotely
- **THEN** the decision is to create it locally

#### Scenario: Download mode, file on both sides differs
- **WHEN** a Download job has an item without baseline on both sides that is not provably the same
- **THEN** the decision is to update the local item from the remote

#### Scenario: Download mode, file only local
- **WHEN** a Download job has an item without baseline that exists only locally
- **THEN** no action is taken and the local file is not deleted

#### Scenario: Upload mode, file only local
- **WHEN** an Upload job has an item without baseline that exists only locally
- **THEN** the decision is to create it remotely

#### Scenario: Merge mode uses reconciliation
- **WHEN** a Merge job has an item without baseline on both sides that is not provably the same
- **THEN** the decision is a create-create conflict

### Requirement: Bootstrap mode applies to the first plan only
A job's Download or Upload bootstrap mode SHALL decide only the items of the job's first plan.
Every later plan SHALL use normal reconciliation, whatever the job's bootstrap mode.

#### Scenario: New local file after a Download bootstrap
- **GIVEN** a Download job whose first plan has run
- **WHEN** a new local file appears and the job is planned again
- **THEN** the file is uploaded, not left alone
