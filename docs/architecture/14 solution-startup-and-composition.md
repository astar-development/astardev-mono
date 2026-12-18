# 14 Solution Startup and Composition

## Architectural Principles

### Composition Happens At The Edge

Business logic must not construct its own dependencies.

Composition occurs only at application boundaries.

Examples:

```text
Daemon
AppHost
Tests
```

The Domain and Sync Engine must remain composition-agnostic.

---

### Dependency Injection Is A Runtime Concern

The Domain should not know:

```text
DI Containers
Service Providers
Hosting Infrastructure
```

The Domain should only know abstractions.

---

### Startup Must Be Deterministic

AStarDev.CloudSync should start the same way every time.

There should be a clearly defined bootstrap sequence.

---

## Runtime Topology

```text
AStarDev.CloudSync.AppHost
        ↓

 ┌───────────────┐
 │   Daemon      │
 └───────┬───────┘
         │
         ├── SyncEngine
         ├── Persistence
         ├── OneDrive
         ├── IPC Server
         └── Observability

 ┌───────────────┐
 │      UI       │
 └───────┬───────┘
         │
         └── IPC Client
```

---

## Startup Sequence

> **Behaviour lives in the spec.**
> The stages, their order, what each recovers, which failures stop the daemon and the progress it reports are specified in
> [`cloudsync/daemon-startup`](../../openspec/specs/cloudsync/daemon-startup/spec.md).
> Where this document and the spec disagree, the spec wins.

Why the sequence is shaped this way:

- The single-instance lock comes first, before the database or the socket is touched, so a second daemon can never damage the running one's state.
- The status channel opens straight after the lock, and never before it: a client can follow startup from the start, but a second daemon cannot take over the running daemon's socket.
- Recovery runs before any background work, so work interrupted by the last shutdown is back in the queue before the scheduler starts.
- Every other request handler is mapped only after the last stage, so a client sees the full contract only once recovery is done.
- In recovery mode the daemon still finishes starting, so clients can say why it is not syncing.

---

## Composition Root

The primary composition root is:

```text
AStarDev.CloudSync.Daemon
```

Responsibilities:

- Service registration
- Lifetime management
- Hosted service registration
- Infrastructure wiring

---

## Aspire Responsibilities

AStarDev.CloudSync.AppHost is responsible for:

```text
Process Orchestration
Observability Wiring
Development Diagnostics
Local Startup Experience
```

Must Not Own:

```text
Business Rules
Sync Rules
Provider Behaviour
```

---

## Hosted Services

Each hosted service should have a single responsibility, such as running the startup sequence, serving IPC or pruning old records.

---

## Lifetime Guidelines

### Singleton

Examples:

```text
Operation Queue
Event Journal
Telemetry Services
```

### Scoped

Examples:

```text
Operation Execution Context
Database Unit Of Work
```

### Transient

Examples:

```text
Operation Handlers
Strategies
Mappers
```

---

## Configuration

Configuration must be strongly typed.

Example:

```csharp
OneDriveOptions
DatabaseOptions
TelemetryOptions
IpcOptions
```

Avoid string-based configuration lookups throughout the codebase.

---

## Health Checks

The daemon should expose health information for:

```text
Database
Provider Connectivity
Queue Health
IPC Availability
```

Health reporting supports both diagnostics and observability.

---

## Test Composition

Tests should be able to replace:

```text
Persistence
Provider
Telemetry
Time
```

with test doubles.

This enables deterministic testing.

A Debug build of the daemon can also replace Provider by configuration:
`CloudSync:Provider=Fake` registers the fake provider after the real composition
method, with a generated tree of `CloudSync:FakeTreeSize` items. The setting and
the fake do not exist in a release build.

---

## Architectural Invariants

```text
Domain is never resolved from DI.
```

```text
Composition occurs at application boundaries only.
```

```text
The daemon owns runtime orchestration.
```

```text
Business logic remains independent of hosting.
```

---

## Architecture Review Checklist

```text
□ Composition occurs only in composition roots

□ Domain has no DI dependencies

□ Hosted services have a single responsibility

□ Startup sequence remains deterministic

□ Infrastructure can be replaced in tests

□ Aspire remains a tooling concern

□ Daemon remains the runtime owner

□ No business logic depends on hosting abstractions
```

---

## Architectural Summary

```text
Domain
    ↓
SyncEngine
    ↓
Infrastructure

Daemon
    ↓
Composes Runtime

AppHost
    ↓
Composes Processes
```

The objective is to ensure that startup, hosting and infrastructure concerns remain separate from business behaviour.
