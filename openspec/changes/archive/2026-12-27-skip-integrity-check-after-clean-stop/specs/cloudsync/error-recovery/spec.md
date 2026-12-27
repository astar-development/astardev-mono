## MODIFIED Requirements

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

## ADDED Requirements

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
