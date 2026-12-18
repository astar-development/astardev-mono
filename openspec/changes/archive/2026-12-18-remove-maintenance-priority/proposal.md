# Proposal

## Why

`OperationPriority.Maintenance` is never used: pruning runs as the hourly `OperationPruningService`, not as a queued operation.
The `cloudsync/operation-execution` "Claim order" requirement still lists maintenance as a priority.
Decision E5 in `seed-execution` was to remove it (#786).

## What Changes

- Remove `Maintenance` from `OperationPriority`.
- Drop the maintenance operation from the claim-order integration test, keeping the priority-then-age check.
- List the claim priorities as user-initiated, interactive, background.
- No migration: `Priority` is stored as an integer and `Maintenance` was the last value, so other values keep their numbers.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `cloudsync/operation-execution`: "Claim order" no longer lists a maintenance priority.

## Impact

- `AStarDev.CloudSync.Domain/OperationPriority.cs` and `AStarDev.CloudSync.TestsIntegration/OperationQueueShould.cs`.
- Out of scope: `OperationPruningService` scheduling and any other priority change.
