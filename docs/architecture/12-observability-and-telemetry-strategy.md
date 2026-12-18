# 12 Observability and Telemetry Strategy

> **Behaviour lives in the spec.**
> Logging, correlation identifiers, OpenTelemetry export, traces, metrics, the event journal, the local telemetry store and progress throttling are specified in [`cloudsync/observability`](../../openspec/specs/cloudsync/observability/spec.md).
> Health checks are in [`cloudsync/error-recovery`](../../openspec/specs/cloudsync/error-recovery/spec.md).
> This document keeps the reasoning behind them.
> Where they disagree, the spec wins.

---

## Why Work Must Be Observable

CloudSync must never look idle while it is doing meaningful work.
Users should be able to see what is happening, why, whether it is making progress and whether they need to act, without reading logs.

## Why Observability Is Part of the Architecture

Instrumentation is designed alongside each feature, not added afterwards.
Every important state transition (sync started, conflict detected, operation queued, started, completed or failed, delta token refreshed) produces telemetry.

## Why Structured Data and Correlation Identifiers

`OperationId=123 ItemId=ABC SyncJobId=XYZ` can be searched and joined; "Failed uploading file." cannot.
Logs, metrics and traces carry the identifiers that let an operator move from a log line to its trace, operation, item and sync job.
The account identifier is personal, so it is written only as a short hash that still correlates.

## Why Source-Generated Logging

Source-generated log messages are cheap, typed and give every event a stable ID, so a log event can be found and filtered by number across versions.

## Why OpenTelemetry and Its Semantic Conventions

OpenTelemetry is the standard for logs, metrics and traces, so any compatible backend can read CloudSync's telemetry.
Its semantic conventions are used where one exists; custom attributes are added only when none fits, prefixed `cloudsync.`.

## Why One Trace per Workflow

A change to a file crosses planning, the queue, an executor and the baseline commit, often across processes.
Linking them in one trace shows how a result came about; a trace per step would not.

## Why the Domain Stays Free of Telemetry

Domain types hold the rules and do no I/O.
Keeping logging and tracing out of them keeps them pure and easy to test; the layers around them instrument the work.

## Why the Daemon Owns Progress

Only the daemon knows how much work is done, so it reports progress and clients only display it.
Progress is throttled to one report per interval, so a fast crawl shows steady movement without flooding the UI.

## Why Telemetry Is Kept Locally Too

The in-app logs, traces and metrics screens must work without an external collector, so the daemon keeps a short local history of its own telemetry, pruned to a retention the user can set.

## Why Aspire Is Optional

The AppHost wires telemetry to the Aspire dashboard for development.
CloudSync must run the same without it: with no OTLP endpoint configured, nothing is exported and the daemon works normally.

## User Trust Indicators

Users should always be able to answer, without reading logs:

- Is AStarDev.CloudSync healthy?
- Is AStarDev.CloudSync making progress?
- Does AStarDev.CloudSync need me?
- Is my data safe?
