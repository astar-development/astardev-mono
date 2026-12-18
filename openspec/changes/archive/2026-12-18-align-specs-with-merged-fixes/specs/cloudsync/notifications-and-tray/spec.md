## ADDED Requirements

### Requirement: Partial resume points at the restart control
A partial resume SHALL tell the user to restart the daemon from Settings > Advanced to start the remaining jobs, and SHALL NOT send them to a screen without a restart control.

#### Scenario: Partial resume
- **WHEN** the user picks resume and the daemon resumes sync but declines some jobs
- **THEN** the user is told sync only partly resumed and pointed at Settings > Advanced > Restart daemon
