# Spec Delta

## MODIFIED Requirements

### Requirement: Recovery mode runs no sync work
In recovery mode the daemon SHALL NOT recover the queue, reconnect accounts or start background sync work.
It SHALL keep answering status queries, report the database as unhealthy, and refuse requests that need sync state with a message saying the database is in recovery.

#### Scenario: Status in recovery mode
- **WHEN** a client asks for status while the daemon is in recovery mode
- **THEN** it gets an answer and the database health check is unhealthy

#### Scenario: Request in recovery mode
- **WHEN** a client asks to list files while the daemon is in recovery mode
- **THEN** the request is rejected with a message saying the database is in recovery
