# Spec Delta

## MODIFIED Requirements

### Requirement: Primary destinations
The client SHALL offer eight primary destinations, in this order: Dashboard, Queue, Conflicts, Activity, History, Audit, Providers and Settings.
It SHALL land on the Dashboard, with its entry selected.
Every screen SHALL have a localised title and glyph.

#### Scenario: Landing
- **WHEN** the client has connected to the daemon
- **THEN** the Dashboard is shown and selected

#### Scenario: Choosing a destination
- **WHEN** the user selects a destination
- **THEN** its screen is shown
