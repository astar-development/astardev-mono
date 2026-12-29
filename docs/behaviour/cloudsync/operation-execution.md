# Operation execution

Defines how CloudSync carries out the work reconciliation decides: a durable queue of operations that survives restarts, runs them with retries, rate-limit back-off, per-item and per-account limits, and sets aside work that keeps failing without blocking the rest.

## Operations are stored before they run
Every operation SHALL be stored in the queue before it runs, and stored operations SHALL survive a daemon restart.
An operation SHALL be one of: upload file, download file, rename remote, rename local, delete remote, delete local.

### Example: Queue survives restart
- **GIVEN** pending operations in the queue
- **WHEN** the daemon restarts
- **THEN** the same operations are still queued

## Operation states
An operation SHALL be pending, running, completed or dead-lettered.
Claiming SHALL make it running and count an attempt; success SHALL make it completed; a failure SHALL return it to pending with a next attempt time, or dead-letter it when it gives up.

### Example: Success
- **WHEN** a claimed operation succeeds
- **THEN** it is completed

### Example: Retryable failure
- **WHEN** a claimed operation fails with a transient error and has attempts left
- **THEN** it is pending again with a later next attempt time

## Transient failures retry with back-off
A transient failure SHALL be retried after a delay that starts at the configured base delay (default 5 seconds) and doubles with each further failure.
After the configured number of attempts (default 5, the first included), the operation SHALL be dead-lettered.

### Example: Back-off then dead letter
- **GIVEN** an operation that fails transiently on every attempt
- **WHEN** it has used all its attempts
- **THEN** it is dead-lettered, after waits that doubled between attempts

## Non-retryable failures dead-letter at once
A permanent failure, an authentication failure or an invalid delta token SHALL dead-letter the operation at once, with no retry.

### Example: Permanent failure
- **WHEN** an operation fails with a permanent provider error
- **THEN** it is dead-lettered after that single attempt

## Rate limits pause the account without using attempts
When the provider rate-limits an operation, it SHALL return to pending without using up an attempt, and every pending operation of the same account SHALL wait at least until the time the provider asked for.

### Example: Rate limited
- **WHEN** the provider answers an operation with a rate limit and a retry-after time
- **THEN** the operation keeps its attempt count and no operation of that account runs before that time

## One failing file never blocks the rest
A dead-lettered operation SHALL stay set aside, and every other operation SHALL continue to run.
A dead-lettered operation SHALL be requeued with its attempts reset, or discarded, only when the user asks.
Discarding a dead-lettered operation SHALL also discard the baseline staged for it, and SHALL leave committed baselines and those staged for other operations unchanged.

### Example: One bad file
- **GIVEN** one operation that always fails permanently and others that succeed
- **WHEN** the queue is worked through
- **THEN** the failing one is dead-lettered and all others complete

### Example: User requeues a dead letter
- **WHEN** the user requeues a dead-lettered operation
- **THEN** it is pending with zero attempts

### Example: User discards a dead letter
- **WHEN** the user discards a dead-lettered operation
- **THEN** the operation and the baseline staged for it are both gone

## Interrupted operations run again after restart
On daemon start, every operation left running SHALL return to pending, keeping the attempt already counted.
Dead-lettered operations SHALL stay dead-lettered.

### Example: Crash while running
- **GIVEN** an operation running when the daemon stopped
- **WHEN** the daemon starts
- **THEN** the operation is pending and its attempt count is unchanged

## One operation per item at a time
CloudSync SHALL never run two operations for the same item at once.
Operations for different items MAY run together.

### Example: Two operations for one item
- **WHEN** an item has two pending operations
- **THEN** the second is not claimed while the first is running

## Claim order
Among due operations, CloudSync SHALL claim first for the account with the fewest running operations, then by priority (user-initiated, interactive, background), then oldest first.
Operations a user started by resolving a conflict SHALL be user-initiated; renames SHALL be interactive; uploads, downloads and deletes SHALL be background.

### Example: Priority then age
- **GIVEN** one account with a background operation and a newer interactive one
- **WHEN** an operation is claimed
- **THEN** the interactive one is claimed first

## Per-account limit
Each account SHALL run at most its own limit of operations at once: 1, 2, 4, 6 or 8, default 4.
A changed limit SHALL apply from the next claim, with no restart.

### Example: Account at its limit
- **GIVEN** an account running as many operations as its limit
- **WHEN** another worker claims
- **THEN** it claims for another account or not at all

## Fair share between accounts
CloudSync SHALL run one worker for every account with pending or running work, plus a shared extra budget (setting `scheduler.extra-operations`: 0, 1, 2, 4, 6 or 8, default 4), and SHALL match the worker count to the queue and the setting while running, with no restart.

### Example: No extra budget
- **WHEN** the extra budget is 0
- **THEN** each account with work runs one operation at a time, whatever its own limit

### Example: Account gains work while running
- **WHEN** an account with no work gets an operation
- **THEN** a worker starts for it without a restart

## Pausing and holding jobs
CloudSync SHALL be able to stop claiming for every job, or for one job, and to resume.
Operations already running SHALL finish; holding a job for removal SHALL wait for them, and SHALL leave operations claimed while held unexecuted.

### Example: Held job
- **WHEN** a job is held
- **THEN** none of its operations starts until it is released

## A local delete removes only the expected content
A local delete SHALL remove a file only while it still holds the content the delete was decided on: its fingerprint when known, otherwise its size and modified time.
A file that differs, is a symbolic link or is reached through one SHALL be kept and the operation dead-lettered.

### Example: File changed after planning
- **WHEN** the file to delete changed after the delete was planned
- **THEN** the file is kept and the operation dead-letters

### Example: Path through a link
- **WHEN** the file is reached through a folder that has become a symbolic link
- **THEN** nothing is deleted

## Completed operations are pruned
Completed operations created longer ago than the retention setting (default 30 days) SHALL be deleted, checked once an hour.
Pending, running and dead-lettered operations SHALL never be pruned.

### Example: Old completed operation
- **WHEN** pruning runs and a completed operation is older than the retention
- **THEN** it is deleted and no other status is touched
