## MODIFIED Requirements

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
