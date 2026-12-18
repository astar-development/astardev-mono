# cloudsync/trust-status Specification

## Purpose

Defines how CloudSync tells users whether they can trust it right now: the daemon reports each job's activity with every number worked out, and the dashboard turns the daemon's snapshot into one overall health, measurable progress and an always-visible attention summary.

## Requirements

### Requirement: The daemon reports activity with every number worked out
For each sync job the daemon SHALL report one activity: its state (initial indexing, working, waiting or healthy), items done and total, percentage, estimated time left and items per second, when it started and last updated.
Clients SHALL show these values as reported and SHALL NOT compute progress or time left themselves.

#### Scenario: Crawl progress
- **WHEN** a job is indexing with a known total
- **THEN** its activity reports items done, the total, the percentage and an estimate of time left

#### Scenario: Unknown total
- **WHEN** the provider cannot say how many items a job has
- **THEN** the activity reports no percentage and no estimate

#### Scenario: Client renders as reported
- **WHEN** a client shows a job's activity
- **THEN** it shows the daemon's percentage and estimate unchanged

### Requirement: Estimates follow recent speed across the whole job
The estimate and rate SHALL be worked out over the last 60 seconds of progress, combining every scope of the job.
Only indexing and working activities SHALL carry an estimate; a waiting activity SHALL carry none, and the estimate SHALL resume after the wait.

#### Scenario: Several scopes
- **WHEN** a job crawls several scopes at once
- **THEN** it reports one estimate for the whole job

#### Scenario: Stall then burst
- **WHEN** progress stalls and then bursts
- **THEN** the estimate moves within a minute

### Requirement: Waiting and stopped work is explained
An activity held back by the provider, such as by a rate limit, SHALL be reported as waiting with the seconds until it tries again.
A job whose scope stopped on an error SHALL be flagged as needing the user; when its account's sign-in was refused it SHALL also say a new sign-in is needed, until the job reports again after the account is reconnected.

#### Scenario: Rate limited
- **WHEN** a job is rate limited
- **THEN** its activity is waiting with the retry seconds and no estimate

#### Scenario: Sign-in refused
- **WHEN** a job stopped because its account's sign-in was refused
- **THEN** its activity asks the user to sign in again

### Requirement: Overall health
A client SHALL derive one overall health from the daemon's dashboard snapshot, taking the first that applies: setup required (no account connected or no folder selected), critical (a provider is unhealthy), attention required (any conflict or error), degraded (an account must sign in again), active
(operations pending or running, items not yet analysed, or no reconciliation yet), otherwise healthy.
While the daemon link is down or before its first snapshot, health SHALL be unknown.

#### Scenario: Conflict waiting
- **WHEN** the snapshot reports one conflict and a connected, healthy provider
- **THEN** health is attention required

#### Scenario: Before the first sync
- **WHEN** folders are selected but no reconciliation has completed
- **THEN** health is active, not healthy

#### Scenario: Link down
- **WHEN** the daemon link is down
- **THEN** health is unknown and the dashboard says it is disconnected

### Requirement: Health never depends on colour alone
Every health and trust level SHALL have its own icon and text as well as its colour.

#### Scenario: Each state distinct
- **WHEN** any two health states are shown
- **THEN** their icons and texts differ

### Requirement: Measurable progress, never a bare "synchronising"
While work is outstanding the dashboard SHALL show progress as a share of items analysed while indexing and synced afterwards, the speed and the time left once the daemon has a rate, and "being worked out" until then.
It SHALL list six pipeline stages, marking the current one, show every stage pending before any sync has run, and every stage done once the queue has drained.

#### Scenario: No rate yet
- **WHEN** work is outstanding and the daemon has no rate
- **THEN** speed is hidden and time left says it is being worked out

#### Scenario: First run
- **WHEN** no sync has run yet
- **THEN** all six stages are pending and none is current

### Requirement: Setup and idle states
When no account is connected or no folder is selected, the dashboard SHALL show a notice that links to the Providers screen instead of sync progress.
When nothing is outstanding it SHALL collapse to an up-to-date summary, including while only dead-lettered operations remain, but never before the first sync check or while the daemon link is down.
It SHALL say how long ago the newest check was, or that none has happened yet.

#### Scenario: No account
- **WHEN** no account is connected
- **THEN** the dashboard asks the user to connect one and hides progress

#### Scenario: Idle
- **WHEN** the queue is empty after a completed check
- **THEN** the dashboard shows an up-to-date summary and how long ago the check was

### Requirement: Attention required is always visible
The dashboard SHALL always show the attention summary, even when every count is zero.
The conflict count SHALL follow conflicts live and link to the Conflicts screen; the queue, providers and recent events SHALL link to their screens.
While the daemon reports sync paused, the dashboard SHALL show a paused notice.

#### Scenario: No problems
- **WHEN** there are no conflicts, errors or warnings
- **THEN** the attention summary is still shown with zero counts

#### Scenario: Conflict link
- **WHEN** the user follows the conflict count
- **THEN** the Conflicts screen opens
