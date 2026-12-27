# Proposal

## Why

Every daemon start runs a full SQLite integrity check before anything else.
On a 2.9 GB database that takes about 90 seconds on an idle machine, and one start took over 15 minutes while other programs were using the memory.
The daemon answers only status queries until the check ends.
A larger SQLite cache was measured and does not help.

## What Changes

- The full check runs only when the last stop was not clean, or when no check has passed in the last 7 days.
- A start that needs no check goes straight to migrations and logs that it skipped the check and when the last one passed.
- A database that turns out to be unreadable while migrations are applied puts the daemon in recovery mode, as a failed check does.
- A database found corrupt is checked again at every start until a check passes.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `cloudsync/error-recovery`: when the integrity check runs at startup.

## Impact

- `AStarDev.CloudSync.Persistence`: `DatabaseInitialiser`, new `IntegrityCheckRecord`, log messages.
- A small new file beside the database, `cloudsync.db.checked`.
- Risk accepted by the owner: damage that happens after a clean stop, such as a disk fault, can go unnoticed for up to 7 days.
