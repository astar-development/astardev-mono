# Proposal

## Why

Two merged fixes changed behaviour the specs only describe loosely.
#780 made the partial-resume notification point at the daemon restart control in Settings > Advanced, but `cloudsync/notifications-and-tray` "Tray menu" only says a partial resume is reported.
#785 removed the unused `Failed` operation status, so operations that gave up are dead-lettered, yet `cloudsync/trust-status` "Setup and idle states" still speaks of "failed operations".

## What Changes

- New requirement in `notifications-and-tray`: a partial resume tells the user they can restart the daemon in Settings > Advanced to start the remaining jobs.
- "Setup and idle states": the up-to-date summary shows while only dead-lettered operations remain.
- Specs only; the code already behaves this way.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `cloudsync/notifications-and-tray`: new requirement "Partial resume points at the restart control" (kept out of "Tray menu", whose text would pass the 500-character limit).
- `cloudsync/trust-status`: "Setup and idle states" names dead-lettered operations instead of failed ones.

## Impact

- `openspec/specs/cloudsync/notifications-and-tray/spec.md` and `openspec/specs/cloudsync/trust-status/spec.md` only.
