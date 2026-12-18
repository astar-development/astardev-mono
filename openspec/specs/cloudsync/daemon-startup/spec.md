# cloudsync/daemon-startup Specification

## Purpose

Defines how the CloudSync daemon starts: a fixed sequence of stages from claiming the single-instance lock to answering every request, what each stage recovers, which failures stop the daemon and which it only logs, and the progress it reports while it starts.

## Requirements

### Requirement: Stages run in a fixed order
The daemon SHALL start through these stages, in this order: process start, open status channel, infrastructure initialisation, state recovery, queue recovery, background services, accept connections.
Each stage SHALL be logged as it starts and as it completes, with its number and the total.
Only after the last stage SHALL the daemon map every other request handler and report running.

#### Scenario: Normal start
- **WHEN** the daemon starts and every stage succeeds
- **THEN** the stages run in order, each logged as starting and complete, and the daemon then reports running

### Requirement: A failed stage stops the daemon
When a stage fails, no later stage SHALL run, the failure SHALL be logged as critical with the stage, its cause and error code `CS-DAEMON-0001`, and the daemon SHALL fail to start with that code's help link.
Cancelling startup SHALL stop it as a cancellation, not as a failed stage.

#### Scenario: Early stage fails
- **WHEN** infrastructure initialisation fails
- **THEN** state recovery and every later stage do not run, and the host start fails naming the stage and cause

#### Scenario: Cancelled
- **WHEN** startup is cancelled
- **THEN** no further stage starts and the start ends as cancelled

### Requirement: One daemon per instance lock
The first stage SHALL claim the single-instance lock that sits beside the IPC socket, before the database or the socket is touched, and SHALL hold it until the daemon stops.
A daemon that cannot claim it SHALL NOT start, saying whether another daemon is running, another daemon holds the lock but does not answer, or the lock cannot be created.

#### Scenario: Second daemon
- **GIVEN** a daemon is running
- **WHEN** a second daemon starts for the same socket
- **THEN** the second fails at process start, saying another daemon is already running

#### Scenario: Lock released
- **WHEN** the daemon stops
- **THEN** the lock is released and the next daemon can start

### Requirement: Status channel opens after the lock
Once the lock is held the status channel SHALL open, as `cloudsync/daemon-ipc` Startup gate describes, and never before, so a second daemon cannot take over the running daemon's socket.
A server that cannot listen SHALL fail the stage.

#### Scenario: Cannot listen
- **WHEN** the IPC server cannot listen
- **THEN** the open status channel stage fails and the daemon does not start

### Requirement: Startup progress
The daemon SHALL report its state as starting with the current step, in this order as reached: starting services, preparing database, loading classification, loading accounts, signing in, recovering operations, counting conflicts, resuming sync, accepting connections.
Signing in SHALL name the account and resuming sync SHALL name the job; the daemon SHALL end on running and ready.

#### Scenario: Steps pushed
- **WHEN** a client subscribes while the daemon starts
- **THEN** it receives each step as it is reached, then running and ready

### Requirement: Preparing the database
Infrastructure initialisation SHALL prepare the database, and a database that cannot be reached or migrated SHALL fail the stage.
On a database in normal mode it SHALL then apply the shipped classification seed, which `cloudsync/file-classification` describes; in recovery mode it SHALL NOT.

#### Scenario: Database unreachable
- **WHEN** the database cannot be reached
- **THEN** the stage fails and the daemon does not start

#### Scenario: Recovery mode
- **WHEN** the database is in recovery mode
- **THEN** the stage succeeds without seeding, so the daemon can report recovery mode

### Requirement: Stored accounts are reconnected
State recovery SHALL reconnect each stored account silently, reporting each one it signs in to.
An account that reconnects SHALL be marked connected; one whose sign-in is refused SHALL be marked as needing reauthentication; one whose provider cannot be reached SHALL keep its status and startup SHALL go on.
Stored accounts that cannot be read or updated SHALL fail the stage.

#### Scenario: Sign-in refused
- **WHEN** an account's silent sign-in is refused at start
- **THEN** the account is marked as needing reauthentication and startup continues

#### Scenario: Provider unreachable
- **WHEN** the provider cannot be reached for an account at start
- **THEN** the account keeps its status and startup continues

### Requirement: Interrupted operations are recovered
Queue recovery SHALL return every operation left running to pending, as `cloudsync/operation-execution` describes, and SHALL log how many it requeued.
A queue that cannot be written SHALL fail the stage.

#### Scenario: Queue cannot be written
- **WHEN** requeuing the interrupted operations fails
- **THEN** the stage fails and the daemon does not start

### Requirement: Sync resumes
Background services SHALL start the operation scheduler, paused if the user left sync paused, and SHALL refresh the open-conflict count.
It SHALL then resume the crawl and the local observation of every enabled sync job, reporting each job.
A job that cannot be resumed, or a conflict count that cannot be read, SHALL be logged and startup SHALL go on; a job list that cannot be read SHALL fail the stage.

#### Scenario: Paused before shutdown
- **GIVEN** the user paused sync before the daemon stopped
- **WHEN** the daemon starts
- **THEN** the scheduler and crawl start paused

#### Scenario: One job fails to resume
- **WHEN** one enabled job cannot be resumed
- **THEN** the failure is logged and the other jobs resume

### Requirement: Recovery mode starts without sync work
In recovery mode, state recovery, queue recovery and background services SHALL succeed without doing their work, and the daemon SHALL log that stored accounts are not reconnected.
The daemon SHALL still finish starting, so clients can see recovery mode, as `cloudsync/error-recovery` describes.

#### Scenario: Corrupt database
- **WHEN** the daemon starts in recovery mode
- **THEN** no account is reconnected, no operation is requeued, no job resumes, and the daemon reports running
