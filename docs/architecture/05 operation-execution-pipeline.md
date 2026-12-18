# 5 Operation Execution Pipeline

> **Behaviour lives in the spec.**
> How operations are queued, claimed, retried, rate-limited, dead-lettered, recovered after a crash, limited per item and per account, paused and pruned is specified in [`cloudsync/operation-execution`](../../openspec/specs/cloudsync/operation-execution/spec.md).
> What happens on disk after a remote folder delete is in [`cloudsync/crawl-and-delta`](../../openspec/specs/cloudsync/crawl-and-delta/spec.md).
> This document keeps the reasoning behind them.
> Where they disagree, the spec wins.

---

## The Pipeline

```text
Observation (filesystem scan, provider deltas)
    ↓
Canonical State Builder
    ↓
Reconciler            (decides; no I/O)
    ↓
Operation Planner     (one operation per action)
    ↓
Persisted Queue
    ↓
Scheduler and Executors
    ↓
Baseline commit by the Sync Engine
```

The Sync Engine decides.
The Operation Queue coordinates.
The Executors perform.

---

## Why Operations Are Durable

An operation must survive a daemon restart, a reboot, a crash and a power cut.
So it is stored before it runs, never after.
If it were run first and stored second, a crash in between would lose the record of work that changed a file, and the next run could not tell whether it happened.

## Why Operations Are Idempotent

A crash can stop the daemon after the work succeeded but before the result was recorded.
The operation then runs again, so running it twice must leave the same state as running it once.
That is also why a failed baseline commit is treated as a transient failure: rerunning is always safe.

## Why Executors Are Dumb

Executors carry out an action ("upload file X"); they never decide whether it should happen.
All decisions are made earlier, in a pure reconciler that can be tested exhaustively.
An executor that made decisions would spread sync logic into I/O code where it cannot be tested without a real provider.

The one check an executor makes is a safety check, not a decision: a local delete removes a file only while it still holds the content the delete was decided on, because the disk can change between planning and execution.

## Why Executors Do Not Write Sync State

```text
Executor → Operation Result → Sync Engine → Baseline
```

Only the Sync Engine changes sync state.
Keeping executors out of it means the baseline always reflects a decision the engine made, never a side effect of how an executor happened to finish.

## Why the Queue Is the Heart of the Daemon

Once every outcome is a stored operation, the daemon gets retries, crash recovery, progress reporting, observability, prioritisation, concurrency control and throttling from one place, instead of each feature building its own.

## Why One Failing File Must Not Block the Rest

A file the provider will never accept (access denied, a corrupt file, a permanent provider failure) would otherwise be retried forever at the head of the queue.
Dead-lettering it sets it aside for the user and lets everything else continue.
Only transient failures are worth retrying; a permanent failure or an expired sign-in will not fix itself, so it is dead-lettered at once.

## Why Rate Limits Pause the Whole Account

Providers throttle per account (OneDrive answers HTTP 429 per account), and calling again during the wait lengthens it.
So a rate limit holds back every operation of that account, not only the one that was refused, and does not use up an attempt, because the operation did nothing wrong.

## Why Fair Share Between Accounts

User trust beats raw throughput: every account with work should show progress at the same time.
Each account with work therefore gets at least one worker, and the extra budget is shared in turn, picking the account with the fewest running operations first.
A per-account limit stops one account from taking every worker and from provoking its own throttling.

## Why Per-Item Locking

Two operations on one item at once (an upload and a rename of the same file) could interleave and leave the item half-renamed or uploaded to the wrong path.
Different items are independent, so they may run together.
