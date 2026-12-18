# cloudsync/observability Specification

## Purpose

Defines what CloudSync makes observable: structured source-generated logs with correlation identifiers, OpenTelemetry metrics and traces that follow work end to end, an append-only event journal, a local telemetry store for the in-app screens, and throttled progress reports, all optional at runtime.

## Requirements

### Requirement: Logs are source-generated with stable event IDs
Production code SHALL write logs only through source-generated log messages, never through direct logger calls.
Every log event ID SHALL be unique across the solution and SHALL fall within the block assigned to its module.

#### Scenario: Direct logger call
- **WHEN** production code calls a logger method directly
- **THEN** the architecture tests fail

#### Scenario: Event ID outside its block
- **WHEN** a module declares a log event ID outside its block, or one already used
- **THEN** the architecture tests fail

### Requirement: Logs carry correlation identifiers
Work on an operation, item, sync job, account or remote item SHALL log inside a scope carrying the identifiers available: `OperationId`, `ItemId`, `SyncJobId`, `AccountId` and `RemoteItemId`.
An identifier that is not available SHALL be left out, never written empty.
`AccountId` SHALL be written only as the first 16 hex characters of its SHA-256.

#### Scenario: Account hashed
- **WHEN** a log is written inside a scope with an account identifier
- **THEN** the log state carries the hashed account identifier, never the clear value

#### Scenario: Missing identifier
- **WHEN** a scope has no remote item identifier
- **THEN** the log state has no `RemoteItemId` entry

### Requirement: Telemetry is exported over OpenTelemetry and optional
Each CloudSync process SHALL collect every activity source and meter named `AStarDev.CloudSync.*` and export logs, metrics and traces over OTLP to the configured endpoint, identifying itself with a service name resource attribute.
When no endpoint is configured, nothing SHALL be exported and the process SHALL run normally, with or without the AppHost.
An endpoint that is not an absolute `http` or `https` URI SHALL stop the process at startup.

#### Scenario: No endpoint
- **WHEN** the daemon starts without an OTLP endpoint
- **THEN** it starts and runs without exporting

#### Scenario: Malformed endpoint
- **WHEN** the configured endpoint is not an absolute http or https URI
- **THEN** the process fails at startup

### Requirement: Domain stays free of telemetry
Domain types SHALL NOT depend on logging or telemetry APIs.

#### Scenario: Telemetry reference in Domain
- **WHEN** a Domain type references a logging or telemetry API
- **THEN** the telemetry contract tests fail

### Requirement: One trace per workflow
Planning, queueing, executing and committing a change to an item SHALL be linked in one trace.
Resolving a conflict and the operations it queues SHALL be linked in one trace.
Trace context SHALL travel with IPC requests, so daemon work for a client request joins the client's trace.
A span for work that fails SHALL be marked as an error.

#### Scenario: Change followed end to end
- **WHEN** a local change is planned, executed and committed
- **THEN** the planning, queue, execution and commit spans share one trace

#### Scenario: Failed operation
- **WHEN** an operation fails
- **THEN** its span is marked as an error

### Requirement: Queue and sync metrics
The daemon SHALL publish queue metrics: pending, running and dead-lettered operations; completed, failed and retried operations; operation duration and queue latency.
It SHALL publish sync metrics: active jobs, open conflicts, conflict resolutions, items synchronised and items indexed.

#### Scenario: Operation completes
- **WHEN** an operation completes
- **THEN** the completed count, operation duration and queue latency are recorded

### Requirement: Performance, provider and process metrics
The daemon SHALL publish crawl, delta and reconciliation durations, provider request counts, and IPC and persistence request counts and durations.

#### Scenario: Delta processed
- **WHEN** a delta page is processed
- **THEN** the delta duration is recorded

### Requirement: Open-conflict count survives restarts
The open-conflict metric SHALL count open and deferred conflicts, SHALL be read from the store after a restart, and SHALL keep its last value when the store cannot be read.

#### Scenario: Open conflicts after restart
- **WHEN** the daemon restarts with conflicts stored
- **THEN** the open-conflict metric reports the stored open and deferred conflicts

#### Scenario: Store failure
- **WHEN** refreshing the open-conflict count fails
- **THEN** the metric keeps its last value

### Requirement: The event journal is append-only
Significant occurrences, including conflicts detected, deferred and resolved, SHALL be appended to the event journal with when they happened, their kind, the identity they concern and diagnostic details.
Entries SHALL never be changed and SHALL be removed only when older than the audit retention.
The journal SHALL list one identity's entries oldest first, and the entries in a time range, optionally of chosen kinds, a page at a time, newest first.

#### Scenario: Entries of one conflict
- **WHEN** a conflict is detected, deferred and then resolved
- **THEN** its entries list as `ConflictDetected`, `ConflictDeferred`, `ConflictResolved`

#### Scenario: Retention
- **WHEN** entries are older than the retention
- **THEN** they are removed and newer ones are kept

### Requirement: Telemetry is kept locally for the in-app screens
The daemon SHALL keep its logs, spans and metric samples in a local store, apart from the sync state, for clients to query.
Entries older than the telemetry retention setting, 7 days by default, SHALL be removed hourly and the space given back to the disk.
A local store failure SHALL drop telemetry without blocking the work being observed.

#### Scenario: Pruning
- **WHEN** the pruning service runs
- **THEN** entries older than the saved retention are removed

#### Scenario: Store failure
- **WHEN** the local telemetry store cannot be written
- **THEN** spans are dropped and the work continues

### Requirement: Progress reports are throttled
Long-running work that reports progress SHALL let at most one report through per interval, admitting the first report at once.

#### Scenario: Fast crawl
- **WHEN** a crawl produces many progress reports within one interval
- **THEN** at most one is sent in that interval
