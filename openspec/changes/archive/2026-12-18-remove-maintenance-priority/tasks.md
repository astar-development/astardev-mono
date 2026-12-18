# Tasks

## 1. Remove the priority

- [x] 1.1 Drop the maintenance operation from `OperationQueueShould.claim_by_priority_then_age`, keeping the priority-then-age check
- [x] 1.2 Remove `Maintenance` from `OperationPriority`; verify no reference to `OperationPriority.Maintenance` remains

## 2. Update the spec

- [x] 2.1 Modify `cloudsync/operation-execution` "Claim order" to list priorities as user-initiated, interactive, background; verify `openspec validate remove-maintenance-priority --strict` passes
