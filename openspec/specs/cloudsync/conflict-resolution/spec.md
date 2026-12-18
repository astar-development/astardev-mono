# cloudsync/conflict-resolution Specification

## Purpose

Defines what happens to a sync conflict after reconciliation finds one: it is stored once, announced and listed until the user decides; the user keeps local, keeps remote, keeps both or defers; every decision is journaled; and nothing is resolved without the user.

## Requirements

### Requirement: A conflict is stored once per item and type
When planning finds a conflict, the daemon SHALL store it as open with its sync job, item, type (create-create, modify-modify, rename-rename or keep-delete) and detection time.
An item that already has an open or deferred conflict of the same type SHALL NOT get a second one.

#### Scenario: New conflict
- **WHEN** planning finds a conflict for an item with no waiting conflict of that type
- **THEN** one open conflict is stored for it

#### Scenario: Conflict already waiting
- **WHEN** planning finds the same conflict again for an item whose conflict is deferred
- **THEN** no new conflict is stored and no new conflict is announced

### Requirement: A detected conflict is journaled and announced
Each newly stored conflict SHALL be recorded in the event journal as `ConflictDetected`.
The daemon SHALL publish a `ConflictDetected` event to subscribed clients carrying the item path and, for each side that still exists, its path, modified time and size.
A side that no longer exists SHALL be described as absent.

#### Scenario: Announced with both sides
- **WHEN** a conflict is detected for a file changed on both sides
- **THEN** subscribers receive `ConflictDetected` with the path and both sides' times and sizes

#### Scenario: Deleted side
- **WHEN** a conflict is detected for a file deleted on one side
- **THEN** that side is described as absent

### Requirement: Waiting conflicts are listed
Clients SHALL be able to list one sync job's open and deferred conflicts, oldest first, a page at a time, with the total the job has.
A page size outside 1 to 500 SHALL be brought into that range, a negative skip SHALL count as zero, and an unknown job SHALL list nothing.
Each listed conflict SHALL say whether it is deferred.

#### Scenario: Paged listing
- **WHEN** a client asks for a page of a job's conflicts
- **THEN** it receives that page oldest first and the job's total

#### Scenario: Deferred conflict listed
- **WHEN** a conflict has been deferred
- **THEN** it is still listed, marked as deferred

### Requirement: Keep local
Keeping local SHALL queue, at user-initiated priority, the work that makes the remote side match the local side: an upload, a remote rename for a rename-rename conflict, or a remote delete when the local side no longer exists.

#### Scenario: Both sides changed
- **WHEN** the user keeps local for a modify-modify conflict
- **THEN** the local file is uploaded over the remote one

### Requirement: Keep remote
Keeping remote SHALL queue, at user-initiated priority, the work that makes the local side match the remote side: a download, a local rename for a rename-rename conflict, or a local delete when the remote side no longer exists.

#### Scenario: Both sides changed
- **WHEN** the user keeps remote for a modify-modify conflict
- **THEN** the remote file is downloaded over the local one

### Requirement: Keep both preserves both versions
When both sides exist, keeping both SHALL first copy the local file beside it as `<name> (Conflict - <yyyy-MM-dd HHmmss>)<extension>`, stamped in UTC, adding ` (2)`, ` (3)` and so on when that name is taken.
The remote version SHALL then take the original path, and the copy SHALL be synchronised as a new file.
When only one side exists, keeping both SHALL keep that side.
If the copy cannot be written, the conflict SHALL stay unresolved and nothing SHALL be queued.

#### Scenario: Both versions kept
- **WHEN** the user keeps both for a modify-modify conflict on `Report.xlsx`
- **THEN** the local content survives as `Report (Conflict - <stamp>).xlsx` and the remote content takes `Report.xlsx`

#### Scenario: Copy name taken
- **WHEN** the conflict copy name already exists
- **THEN** a numeric suffix is added to the copy name

### Requirement: Defer leaves the item alone
Deferring SHALL mark the conflict deferred, change nothing about the item, queue no work and journal `ConflictDeferred`.
A deferred conflict SHALL stay listed and SHALL be resolvable later with any other choice.
Synchronisation of other items SHALL continue.

#### Scenario: Defer
- **WHEN** the user defers a conflict
- **THEN** the conflict is listed as deferred, no operation is queued and the item is unchanged

#### Scenario: Resolve later
- **WHEN** the user later keeps local for a deferred conflict
- **THEN** it is resolved like an open conflict

### Requirement: A resolved conflict is removed and journaled
After keep local, keep remote or keep both queues its work, the conflict SHALL be removed from the store.
The decision SHALL be journaled as `ConflictResolved` with the choice and any copy path, and subscribers SHALL receive a `ConflictResolved` event.
Deferring SHALL NOT publish `ConflictResolved`.

#### Scenario: Resolution recorded
- **WHEN** the user keeps local for a conflict
- **THEN** the conflict is no longer stored or listed, the journal holds `ConflictResolved` with `KeepLocal`, and subscribers receive `ConflictResolved`

### Requirement: Resolutions that cannot apply are refused or closed
A conflict that does not exist, or is no longer open or deferred, SHALL be refused.
A conflict whose item has an operation pending or running SHALL be refused, leaving the conflict waiting.
A conflict whose item no longer has any local, remote or known state SHALL be closed and journaled without queueing work, since no version remains to preserve.

#### Scenario: Unknown conflict
- **WHEN** a client resolves a conflict id that is not stored
- **THEN** the resolution is refused

#### Scenario: Item state forgotten
- **WHEN** the user resolves a conflict whose item has no state left
- **THEN** the conflict is removed and journaled and no operation is queued

### Requirement: Many conflicts with one choice
A resolve request SHALL carry one or more conflict ids and one choice, applied to each conflict in turn.
A request with no ids SHALL be a validation error.
When some conflicts cannot be resolved, the others SHALL stay resolved and the reply SHALL be rejected with one sentence for each kind of failure.

#### Scenario: Bulk choice
- **WHEN** a client resolves three conflicts with keep both
- **THEN** each of the three is resolved with keep both

#### Scenario: Partial failure
- **WHEN** one of several conflicts in a request does not exist
- **THEN** the rest are resolved and the reply is rejected with the reason

### Requirement: Nothing is resolved without the user
No conflict SHALL be resolved automatically.
A client SHALL ask the user to confirm a choice, for the focused conflict or every ticked one, before sending it, and SHALL send nothing if the user cancels.
Keep both SHALL be presented as the safest choice in a way that does not rely on colour alone.

#### Scenario: Confirmation required
- **WHEN** the user picks keep remote for ticked conflicts
- **THEN** nothing is sent until the user confirms

#### Scenario: Safest choice promoted
- **WHEN** the conflict actions are shown
- **THEN** keep both is labelled as the safest choice

### Requirement: Clients count every waiting conflict
On connecting, a client SHALL load the first page of every job's waiting conflicts, oldest first, keep each job's total and follow detected and resolved conflicts.
A detected conflict of a job that still has pages to load SHALL raise that job's total without being listed, so the next page starts in the right place, and a resolution SHALL NOT be counted twice.
The dashboard, the tray badge and the conflicts count SHALL show the sum of the totals, not the number loaded.

#### Scenario: Conflict beyond the loaded pages
- **WHEN** a conflict is detected for a job whose later pages are not loaded
- **THEN** the job's total rises and the conflict is not added to the list

#### Scenario: Next page
- **WHEN** the user loads more conflicts
- **THEN** the page after those shown is added for each job

### Requirement: Deep links reach a conflict
A link naming a conflict, from a notification or the dashboard, SHALL open the Conflicts screen with that conflict's details shown; a link naming an unknown conflict SHALL leave the selection alone.

#### Scenario: Notification link
- **WHEN** the user opens a conflict notification
- **THEN** the Conflicts screen shows that conflict's details
