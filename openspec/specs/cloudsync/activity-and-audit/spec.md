# cloudsync/activity-and-audit Specification

## Purpose

Defines the screens that show what CloudSync is doing and has done: Activity for live work, Queue for operations and dead letters, History for finished operations, Audit for the journal of significant decisions, operation details, CSV export, and the advanced diagnostics screens.

## Requirements

### Requirement: Activity screen
The Activity screen SHALL render each job's activity as the daemon reports it, showing a waiting job's retry seconds, what needs the user, and a request to sign in again when the account was refused.
It SHALL list the daemon's pending and running operations newest first, filterable by type and path, follow the queue and say when it empties, and open the operation a link names.
With nothing reported, it SHALL hide the daemon section.

#### Scenario: Waiting job
- **WHEN** a job is rate limited
- **THEN** the Activity screen shows it waiting with the seconds until it retries

#### Scenario: Queue empties
- **WHEN** the last pending operation finishes
- **THEN** the screen says the queue is empty

### Requirement: Activity screen stays cheap while hidden
While hidden, the Activity screen SHALL leave its rows alone and, when shown again, show the latest queue, dropping a filter whose choice has left the queue and opening an operation queued while it was hidden.
It SHALL replace its rows without raising an event per row.

#### Scenario: Shown again
- **WHEN** the Activity screen is shown after the queue changed while hidden
- **THEN** it shows the latest queue

### Requirement: Queue screen
The Queue screen SHALL show a real count per status, once the daemon has reported, and each account's running operations against its limit.
It SHALL list running operations above pending ones, each newest queued first, even when filtered by provider or type, and follow the queue.
It SHALL point conflicts to their own screen rather than list them.

#### Scenario: Before the first report
- **WHEN** the daemon has not yet reported the queue
- **THEN** no counts are shown

### Requirement: Dead letters
The Queue screen SHALL list dead letters a page at a time, each card showing the path (or the item id when the item is unknown), the account when there is one, and the recorded error as message, code and help link.
Text that is not a recognised error SHALL be shown unchanged, and only an https link SHALL be openable.
A Graph 409 SHALL be explained as a refused write, not a sync conflict.

#### Scenario: Unrecognised error
- **WHEN** a dead letter's error does not match the recorded form
- **THEN** its full text is shown without a link

### Requirement: Dead-letter actions
Each dead-letter card SHALL offer retry, ignore and details.
A details panel SHALL stay open through refreshes that still list its operation, and close once it is retried, ignored or no longer listed.

#### Scenario: Retry
- **WHEN** the user retries a dead letter
- **THEN** the retry is sent and its details panel closes

### Requirement: Resolving every dead letter
Resolving all dead letters SHALL first ask for confirmation with the count the daemon holds now, including dead letters not loaded, and send nothing if cancelled.
If the daemon refuses because the count changed, the client SHALL ask again with the new count; if asking again would not help, it SHALL show the daemon's reason.

#### Scenario: Count changed
- **WHEN** more dead letters arrive before the user confirms
- **THEN** the daemon refuses and the client asks again with the new count

### Requirement: History screen
The History screen SHALL list finished operations most recently finished first, dated by when they completed or were dead-lettered, or when they were queued if no finish time was recorded.
It SHALL filter by provider, type, status, local date range and path, keep the chosen provider when it reloads, keep the list and show the reason when the daemon cannot answer, and open the operation a link names once loaded.
It SHALL NOT offer an audit tab.

#### Scenario: Filter by day
- **WHEN** the user filters History to one local day
- **THEN** only operations finished on that local day are listed

### Requirement: Audit screen
Audit SHALL be its own destination listing the event journal's entries newest first, loading older entries below those shown until none remain.
Each audit read SHALL first remove entries older than the audit retention.
When the daemon fails, the shown entries SHALL stay with the reason.

#### Scenario: Older entries
- **WHEN** the user loads more on the Audit screen
- **THEN** older entries are added below until none remain

### Requirement: Operation details
Operation details SHALL open in a panel without leaving the current screen, and closing them twice SHALL leave them closed.

#### Scenario: Open details
- **WHEN** the user opens an operation's details from History
- **THEN** History stays shown with the details panel open

### Requirement: Export
History and audit SHALL be exportable as CSV produced by the daemon, saved as UTF-8 under a suggested name to a file the user chooses; History SHALL export with the filters it shows.
Nothing SHALL be written, or asked of the daemon, if the user dismisses the dialog; a daemon or save failure SHALL be shown on the screen.

#### Scenario: Dismissed
- **WHEN** the user dismisses the save dialog
- **THEN** nothing is written

### Requirement: Diagnostics screens
The Logs and Traces screens SHALL show the daemon's stored entries matching the filters sent; Metrics SHALL show current values and the last hour of history; Diagnostics SHALL show the daemon's diagnostics.
When the daemon is unreachable, each SHALL keep what it shows and say why.

#### Scenario: Metrics
- **WHEN** the Metrics screen loads
- **THEN** it asks the daemon for the last hour
