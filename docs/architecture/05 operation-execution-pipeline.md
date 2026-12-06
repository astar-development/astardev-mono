# 5 Operation Execution Pipeline

## Architectural Principles

### Operations Are Durable

An operation must survive:

- Daemon restart
- Machine reboot
- Process crash
- Power failure

Operations are always persisted before execution begins.

```text
Operation
    ↓
Persist
    ↓
Execute
```

Never:

```text
Execute
    ↓
Persist
```

---

### Operations Are Idempotent

Every operation must be safely re-runnable.

Example:

```text
Upload succeeds
↓
Daemon crashes
↓
Operation retried
```

Retrying must not corrupt sync state.

---

### Executors Are Dumb

Executors perform work.

Executors do not make sync decisions.

Bad:

```text
Executor
    ↓
Should I upload?
```

Good:

```text
Executor
    ↓
Upload File X
```

All decisions occur earlier in the pipeline.

---

### The Operation Queue Is The Heart Of The Daemon

The queue provides:

- Durability
- Retry handling
- Recovery
- Observability
- Rate limiting
- Prioritisation
- Concurrency control

The queue is the primary architectural component of the daemon.

---

## High-Level Pipeline

```text
Filesystem / Graph Changes
            ↓
Observation
            ↓
Canonical State Builder
            ↓
Reconciler
            ↓
Sync Decision
            ↓
Operation Planner
            ↓
Persist Operations
            ↓
Scheduler
            ↓
Executors
            ↓
Operation Result
            ↓
Sync Engine
            ↓
Snapshot Update
            ↓
Event Journal
```

---

## Stage 1 - Observation

Sources:

```text
Filesystem Watcher
Filesystem Scanner
Graph Delta Feed
```

Produces:

```text
ObservedChange
```

Examples:

```text
FileCreated
FileModified
FileDeleted
FileRenamed
```

---

## Stage 2 - Canonical State Builder

Builds:

```text
CanonicalItemState
```

From:

```text
KnownSnapshot
LocalSnapshot
RemoteSnapshot
```

---

## Stage 3 - Reconciliation

Input:

```text
CanonicalItemState
```

Output:

```text
SyncDecision
```

Examples:

```text
NoOp
UpdateRemote
RenameLocal
Conflict
```

No execution occurs here.

---

## Stage 4 - Operation Planning

A decision is transformed into executable operations.

Example:

```text
UpdateRemote
```

may produce:

```text
ReadFile
UploadFile
VerifyUpload
CommitSnapshot
```

One decision may generate multiple operations.

---

## Stage 5 - Queue Persistence

Operations are stored before execution.

Example:

| Id | Status |
| -- | ------ |
| 101 | Pending |
| 102 | Pending |
| 103 | Pending |

After persistence they become eligible for scheduling.

---

## Stage 6 - Scheduling

The scheduler selects executable work.

Rules:

- Do not process conflicting operations concurrently.
- Do not process multiple active operations for the same item.
- Respect concurrency limits.
- Respect provider throttling limits.

---

## Operation State Machine

```csharp
public enum OperationStatus
{
    Pending,
    Running,
    Completed,
    Failed,
    DeadLetter
}
```

### Success Path

```text
Pending
    ↓
Running
    ↓
Completed
```

### Retry Path

```text
Pending
    ↓
Running
    ↓
Failed
    ↓
Pending
```

### Terminal Failure Path

```text
Pending
    ↓
Running
    ↓
Failed
    ↓
DeadLetter
```

---

## Dead Letter Queue

One problematic file must never block overall synchronisation.

Examples:

```text
AccessDenied
CorruptFile
PermanentProviderFailure
RepeatedExecutionFailure
```

After a configurable retry threshold:

```text
DeadLetter
```

The system continues processing all other work.

---

## Operation Priorities

```csharp
public enum OperationPriority
{
    UserInitiated,
    Interactive,
    Background,
    Maintenance
}
```

### UserInitiated

Examples:

```text
Manual Sync
Conflict Resolution
```

Highest priority.

### Background

Examples:

```text
Normal Uploads
Normal Downloads
```

Default priority.

### Maintenance

Examples:

```text
Snapshot Pruning
Database Cleanup
```

Lowest priority.

---

## Executors

Examples:

```text
IOneDriveExecutor
ILocalFileExecutor
```

Operation types:

```text
UploadFileOperation
DownloadFileOperation
RenameRemoteOperation
RenameLocalOperation
DeleteRemoteOperation
DeleteLocalOperation
```

Executors only perform work against their environment.

`DownloadFileOperation` also records the file it wrote as a local observation, with the hash taken while writing, so the watcher's scan does not read it again.
The record shows only what the disk holds: a file changed since the write is read, and one changed while being recorded is scanned again.
A failure to record does not fail the operation.
A baseline is still committed only by the sync engine.

`DeleteLocalOperation` removes a file only while it still holds the content the delete was decided on: its fingerprint when one is known, otherwise its size and modified time.
A planned delete compares with the baseline; a delete the user chose in a conflict compares with the local observation they resolved.
A file that differs, or that is a symbolic link or reached through one, is kept and the operation dead-letters.

---

## Snapshot Commit Stage

Executors do not update sync state directly.

Bad:

```text
Executor
    ↓
Update Snapshot
```

Good:

```text
Executor
    ↓
Operation Result
    ↓
Sync Engine
    ↓
Update Snapshot
```

This preserves the rule:

> Only the Sync Engine can mutate sync state.

---

## Folder Removal Post-Step

Operations act on files only. The local folders of a remote folder delete are not removed by an operation but by a Sync Engine step that runs after planning in each synchronisation round, using the folder records of doc 06. Records are judged deepest first:

| State of the record | Action |
| -- | -- |
| A pending, running or dead-lettered operation, or an open or deferred conflict, belongs to an item at or below the folder (by its current or baseline path) | Keep the record and try again next round |
| A remote folder is indexed at the path again, or no scope covers it | Drop the record |
| The folder is empty | Remove it, then drop the record |
| The folder is missing or holds anything, including untracked and hidden files | Drop the record |
| The path is the sync root, lies outside it, or is a symbolic link or reached through one | Leave the disk alone and drop the record |
| The disk refuses the removal | Log it, keep the record and those of the folders above, and go on with the others |

The step removes one empty folder at a time. It never removes recursively and never deletes a file. Removal waits for the next round after the last operation finishes.

---

## Crash Recovery

Example:

```text
Operation 123
Status = Running
```

Daemon restart:

```text
Find Running Operations
    ↓
Mark Failed
    ↓
Increment Attempt Count
    ↓
Requeue If Eligible
```

No special-case recovery logic is required.

---

## Concurrency Rules

Per-item locking is required.

Bad:

```text
Upload report.docx
Rename report.docx
```

Running simultaneously.

Good:

```text
Lock Item
    ↓
Execute Operation
    ↓
Unlock Item
```

Different items may execute concurrently.

The same logical item may not.

### Per-Account Limit

Providers throttle per account (OneDrive answers HTTP 429 per account), so each account has its own limit on running operations: 1, 2, 4, 6 or 8, default 4. The user sets it on Settings > Synchronisation; it is stored on the account and applies from the next claim, with no restart.

The limit is enforced inside the single claim statement, like the per-item lock, so concurrent workers cannot both take an account's last slot.
The claim looks for each job's best candidate through the `(SyncJobId, Status, Priority, CreatedUtc)` index and skips accounts already at their limit, so an account at its limit costs no scan of its backlog.

### Fair Share Between Accounts

Every account with work makes visible progress at the same time; user trust beats raw throughput.

- **Floor:** every account with pending or running operations gets at least one worker.
- **Extra budget:** a shared pool of extra workers, the `scheduler.extra-operations` setting: 0, 1, 2, 4, 6 or 8, default 4. 0 means strictly one operation per account, so per-account limits above 1 have no effect.
  The user sets it on Settings > Synchronisation; while it is 0 that section says per-account limits above 1 have no effect.
  The UI cannot reference Ports, so the allowed values are copied to `SetSetting.ExtraParallelOperationsAllowedValues` in IPC, and a test keeps the two lists equal.
- **Per-account limit is the maximum:** an account never runs more than its own limit, whatever the budget.

The scheduler runs `accounts with work + extra budget` workers. It recomputes that number every poll interval from the queue and the setting, starting workers when accounts gain work or the budget rises; a worker no longer needed stops once its current operation ends. Nothing needs a restart.

The claim hands out the workers fairly: among accounts below their limit it picks the one with the fewest running operations, then priority, then age.
Extra workers therefore go to accounts in turn instead of one account taking them all; an account at its limit is skipped and the worker serves the next account.

---

## Summary

The operation queue is the system's central nervous system.

All reconciliation outcomes eventually become durable operations.

Once represented as operations, the daemon automatically gains:

- Retry behaviour
- Crash recovery
- Progress reporting
- Observability
- Prioritisation
- Concurrency control
- Throttling control

The Sync Engine decides.
The Operation Queue coordinates.
The Executors perform.
