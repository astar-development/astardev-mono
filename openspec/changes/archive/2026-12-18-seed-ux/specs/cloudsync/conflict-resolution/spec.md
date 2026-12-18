# Spec Delta

## ADDED Requirements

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
