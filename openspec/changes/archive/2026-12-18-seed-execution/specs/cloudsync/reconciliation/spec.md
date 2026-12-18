# Spec Delta

## ADDED Requirements

### Requirement: Bootstrap mode applies to the first plan only
A job's Download or Upload bootstrap mode SHALL decide only the items of the job's first plan.
Every later plan SHALL use normal reconciliation, whatever the job's bootstrap mode.

#### Scenario: New local file after a Download bootstrap
- **GIVEN** a Download job whose first plan has run
- **WHEN** a new local file appears and the job is planned again
- **THEN** the file is uploaded, not left alone
