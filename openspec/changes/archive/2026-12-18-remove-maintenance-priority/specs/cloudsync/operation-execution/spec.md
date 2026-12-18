## MODIFIED Requirements

### Requirement: Claim order
Among due operations, CloudSync SHALL claim first for the account with the fewest running operations, then by priority (user-initiated, interactive, background), then oldest first.
Operations a user started by resolving a conflict SHALL be user-initiated; renames SHALL be interactive; uploads, downloads and deletes SHALL be background.

#### Scenario: Priority then age
- **GIVEN** one account with a background operation and a newer interactive one
- **WHEN** an operation is claimed
- **THEN** the interactive one is claimed first
