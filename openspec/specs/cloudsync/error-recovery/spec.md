# cloudsync/error-recovery Specification

## Purpose

Defines how CloudSync identifies its errors and recovers from failures outside the operation queue: one error-code and help-link scheme, a database integrity check that puts the daemon in recovery mode, accounts whose sign-in has expired, and local file failures.

## Requirements

### Requirement: Every error case has a code and help link
Every error case CloudSync defines SHALL carry an error code of the form `CS-<MODULE>-<NNNN>`, where `<MODULE>` is 2 to 12 capital letters and `<NNNN>` is four digits.
Each code SHALL be used by one error case only.
Each error case SHALL carry a help link `https://astardevelopment.co.uk/errors/<code>`.

#### Scenario: Well-formed code
- **WHEN** a code such as `CS-DAEMON-0001` is created
- **THEN** it is accepted

#### Scenario: Malformed code
- **WHEN** a code that does not match the form is created
- **THEN** creation fails with an invalid-code error

#### Scenario: Duplicate code
- **WHEN** two error cases share a code
- **THEN** the architecture tests fail

### Requirement: A corrupt database puts the daemon in recovery mode
At startup the daemon SHALL check the database's integrity when a check is due, then apply migrations, then switch on write-ahead logging.
If the check finds a problem, or the file is not a readable database, the daemon SHALL enter recovery mode and leave the file untouched for diagnosis.

#### Scenario: Healthy database
- **WHEN** the integrity check passes
- **THEN** migrations are applied and the daemon runs normally

#### Scenario: Corrupt database
- **WHEN** the integrity check fails
- **THEN** the daemon enters recovery mode and the database file is left untouched

#### Scenario: Unreadable file after a skipped check
- **GIVEN** the check was skipped
- **WHEN** the file turns out not to be a readable database while migrations are applied
- **THEN** the daemon enters recovery mode

### Requirement: Recovery mode runs no sync work
In recovery mode the daemon SHALL NOT recover the queue, reconnect accounts, seed classification or start background sync work.
It SHALL keep answering status queries, report the database as unhealthy, and refuse requests that need sync state with a message saying the database is in recovery.

#### Scenario: Status in recovery mode
- **WHEN** a client asks for status while the daemon is in recovery mode
- **THEN** it gets an answer and the database health check is unhealthy

#### Scenario: Request in recovery mode
- **WHEN** a client asks to tag files while the daemon is in recovery mode
- **THEN** the request is rejected with a message saying the database is in recovery

### Requirement: An expired sign-in marks the account
When a provider refuses an account's stored sign-in, at startup or on any later call, the account SHALL be marked as needing a new sign-in.
Any other failure to reconnect at startup SHALL leave the account as it is, to be tried again later.
Clients SHALL see such an account as needing reauthentication, and the provider health check SHALL report degraded, naming the account.

#### Scenario: Refused at startup
- **WHEN** the provider refuses an account's stored sign-in while the daemon starts
- **THEN** the account is marked as needing a new sign-in

#### Scenario: Refused during sync
- **WHEN** a provider call for an account fails with an authentication failure
- **THEN** the account is marked as needing a new sign-in

#### Scenario: Health reported
- **WHEN** an account needs a new sign-in
- **THEN** the provider health check is degraded and names the account

### Requirement: Local file failures
Local file access SHALL refuse any path that resolves outside the sync root, as a permanent failure that names its help link.
A file that cannot be opened, written, moved or deleted, including a locked or access-denied file, SHALL fail as permanent.
A source stream that breaks while a download is written SHALL fail as transient.
A failed write SHALL leave no temporary file behind, and deleting or moving an item that is already gone SHALL count as done.

#### Scenario: Path escapes the root
- **WHEN** an operation names a path outside the sync root
- **THEN** it fails as permanent with a help link

#### Scenario: Locked file
- **WHEN** a local file cannot be opened because it is locked
- **THEN** the failure is permanent

#### Scenario: Broken download stream
- **WHEN** the stream being written to disk breaks
- **THEN** the failure is transient and no temporary file is left

### Requirement: The integrity check runs only when due
A check SHALL be due when the last stop was not clean, when no check has passed in the last 7 days, or when the last check found a problem or did not finish.
Any other start SHALL skip the check and log that it did, with the time the last check passed.

#### Scenario: Clean stop and a recent check
- **GIVEN** the daemon stopped cleanly and a check passed no more than 7 days ago
- **WHEN** the daemon starts
- **THEN** it skips the check and applies migrations

#### Scenario: Unclean stop
- **GIVEN** the daemon crashed or was killed
- **WHEN** the daemon starts
- **THEN** it checks the database's integrity, however recent the last check

#### Scenario: Old check
- **GIVEN** the last check passed more than 7 days ago, or no check is recorded
- **WHEN** the daemon starts
- **THEN** it checks the database's integrity

#### Scenario: Still corrupt at the next start
- **GIVEN** the last start entered recovery mode because the check failed
- **WHEN** the daemon starts again on the same file
- **THEN** it checks again and enters recovery mode
