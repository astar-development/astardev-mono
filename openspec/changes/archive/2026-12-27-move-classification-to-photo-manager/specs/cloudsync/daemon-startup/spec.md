# Spec Delta

## MODIFIED Requirements

### Requirement: Startup progress
The daemon SHALL report its state as starting with the current step, in this order as reached: starting services, preparing database, loading accounts, signing in, recovering operations, counting conflicts, resuming sync, accepting connections.
Signing in SHALL name the account and resuming sync SHALL name the job; the daemon SHALL end on running and ready.

#### Scenario: Steps pushed
- **WHEN** a client subscribes while the daemon starts
- **THEN** it receives each step as it is reached, then running and ready

### Requirement: Preparing the database
Infrastructure initialisation SHALL prepare the database, and a database that cannot be reached or migrated SHALL fail the stage.

#### Scenario: Database unreachable
- **WHEN** the database cannot be reached
- **THEN** the stage fails and the daemon does not start

#### Scenario: Recovery mode
- **WHEN** the database is in recovery mode
- **THEN** the stage succeeds, so the daemon can report recovery mode
