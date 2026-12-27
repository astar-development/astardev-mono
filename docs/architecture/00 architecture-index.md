# Architecture Index

## Purpose

This document is the entry point for the AStarDev.CloudSync architecture.

It provides:

- Recommended reading order
- Document purpose
- Key decisions
- Cross-document relationships
- Architectural principles

This index should be updated whenever a new architectural document is added.

---

## Core Architectural Philosophy

AStarDev.CloudSync optimises for:

```text
Correctness
    ↓
Observability
    ↓
Recoverability
    ↓
User Trust
```

before:

```text
Convenience
Performance
Automation
```

Fundamental principle:

```text
Never silently lose user data.
```

---

## Recommended Reading Order

### Foundation Layer

#### 1. Sync State Model

Behaviour: specified in [`cloudsync/sync-state`](../behaviour/cloudsync/sync-state.md); this document keeps the rationale.

Purpose:

```text
Defines the canonical state model.
```

Key Decisions:

- Known State is authoritative.
- Local and Remote are observations.
- Identity and path are separate concepts.

---

#### 2. Reconciliation Algorithm

Behaviour: specified in [`cloudsync/reconciliation`](../behaviour/cloudsync/reconciliation.md); this document keeps the rationale.

Purpose:

```text
Defines how state becomes decisions.
```

Key Decisions:

- Reconciliation is deterministic.
- Decisions precede execution.
- No silent conflict resolution.

---

#### 3. Reconciliation Decision Table

Behaviour: specified in [`cloudsync/reconciliation`](../behaviour/cloudsync/reconciliation.md); this document keeps the rationale.

Purpose:

```text
Defines conflict and merge outcomes.
```

Key Decisions:

- Competing intent becomes conflict.
- Orthogonal changes may be merged.

---

#### 4. Rename Detection Rules

Behaviour: specified in [`cloudsync/rename-detection`](../behaviour/cloudsync/rename-detection.md); this document keeps the rationale.

Purpose:

```text
Defines identity-based rename detection.
```

Key Decisions:

- Rename is first-class.
- False-negative rename is preferable to false-positive rename.

---

### Execution Layer

#### 5. Operation Execution Pipeline

Behaviour: specified in [`cloudsync/operation-execution`](../behaviour/cloudsync/operation-execution.md); this document keeps the rationale.

Purpose:

```text
Defines durable operation execution.
```

Key Decisions:

- Operation Queue is the heart of the daemon.
- Operations are durable.
- Executors are dumb.

---

#### 6. Initial Crawl and Delta Synchronisation

Behaviour: specified in [`cloudsync/crawl-and-delta`](../behaviour/cloudsync/crawl-and-delta.md) and [`cloudsync/sync-scopes`](../behaviour/cloudsync/sync-scopes.md); this document keeps the rationale.

Purpose:

```text
Defines onboarding and steady-state sync.
```

Key Decisions:

- Selective sync is first-class.
- Delta mode is the normal operating mode.
- Files On-Demand is post-MVP.

---

#### 7. Daemon and UI Inter-Process Communication Contract

Behaviour: specified in [`cloudsync/daemon-ipc`](../behaviour/cloudsync/daemon-ipc.md); this document keeps the rationale.

Purpose:

```text
Defines all daemon/UI communication.
```

Key Decisions:

- Daemon owns state.
- UI is a client.
- Commands, Queries and Events are separate concerns.

---

### User Safety Layer

#### 8. Conflict Resolution UX

Behaviour: specified in [`cloudsync/conflict-resolution`](../behaviour/cloudsync/conflict-resolution.md); this document keeps the rationale.

Purpose:

```text
Defines user-facing conflict behaviour.
```

Key Decisions:

- Conflicts are not errors.
- Data safety takes precedence.

---

#### 9. Provider Abstraction and OneDrive Integration

Behaviour: specified in [`cloudsync/cloud-provider`](../behaviour/cloudsync/cloud-provider.md); this document keeps the rationale.

Purpose:

```text
Defines provider boundaries.
```

Key Decisions:

- Providers expose capabilities.
- Sync Engine owns synchronisation decisions.
- RemoteItemId is a domain concept.

---

#### 10. Error Handling and Recovery Strategy

Behaviour: specified in [`cloudsync/error-recovery`](../behaviour/cloudsync/error-recovery.md); this document keeps the rationale.

Purpose:

```text
Defines failure classification and recovery.
```

Key Decisions:

- Errors are expected.
- Recovery before failure.
- One item must not stop synchronisation.

---

### Governance Layer

#### 11. Solution Structure and Module Boundaries

Purpose:

```text
Defines code ownership and dependencies.
```

Key Decisions:

- Domain depends on nothing.
- Boundary contracts (provider and store ports) live in Ports, not Domain.
- Dependency direction is enforced.
- Architectural erosion should be difficult.

---

#### 12. Observability and Telemetry Strategy

Behaviour: specified in [`cloudsync/observability`](../behaviour/cloudsync/observability.md); this document keeps the rationale.

Purpose:

```text
Defines telemetry architecture.
```

Key Decisions:

- OpenTelemetry first.
- Semantic conventions before custom conventions.
- Progress must be observable.

---

#### 13. User Trust and Activity Model

Behaviour: specified in [`cloudsync/trust-status`](../behaviour/cloudsync/trust-status.md); this document keeps the rationale.

Purpose:

```text
Defines user-visible system behaviour.
```

Key Decisions:

- Every significant state has a visible representation.
- Trust is built through visibility.
- Progress is reported by the daemon.

---

#### 14. Solution Startup and Composition

Behaviour: daemon startup is specified in [`cloudsync/daemon-startup`](../behaviour/cloudsync/daemon-startup.md); this document keeps the composition rules and the rationale.
The file listing the photo and file manager reads has no document; it is specified in [`cloudsync/file-statistics`](../behaviour/cloudsync/file-statistics.md).

Purpose:

```text
Defines where the runtime is composed and how the daemon starts.
```

Key Decisions:

- Composition happens only at the edges.
- The single-instance lock is claimed before anything else.
- Clients see the full contract only after recovery.

---

### User Experience Layer

#### 17. Dashboard and User Trust Overview

Behaviour: specified in [`cloudsync/trust-status`](../behaviour/cloudsync/trust-status.md); this document keeps the rationale.

Purpose:

```text
Defines the trust dashboard.
```

Key Decisions:

- The dashboard answers: safe, healthy, progressing, action needed.
- Never show only "Synchronising".
- Attention Required is always visible.

---

#### 18. UI Architecture, Theming and Localisation Strategy

Behaviour: specified in [`cloudsync/theming-and-localisation`](../behaviour/cloudsync/theming-and-localisation.md); this document keeps the rationale.

Purpose:

```text
Defines theme, language and culture architecture.
```

Key Decisions:

- Theme is a first-class concept; no hard-coded colours.
- No hard-coded user-visible strings.
- Health never relies on colour alone.

---

#### 19. Navigation and Screen Architecture

Behaviour: specified in [`cloudsync/navigation-and-shell`](../behaviour/cloudsync/navigation-and-shell.md); this document keeps the rationale.

Purpose:

```text
Defines the navigation rail, screens, status bar and tray lifecycle.
```

Key Decisions:

- Eight primary destinations, landing on the Dashboard; advanced screens sit under Settings.
- Closing the window minimises to the tray.

---

#### 20. Configuration and Onboarding UX

Behaviour: specified in [`cloudsync/onboarding-and-settings`](../behaviour/cloudsync/onboarding-and-settings.md); this document keeps the rationale.

Purpose:

```text
Defines first run and configuration.
```

Key Decisions:

- Nothing synchronises until the user has explicitly chosen scopes.
- Every configuration action explains its consequences.

---

#### 21. Conflict Resolution UX (screens)

Behaviour: specified in [`cloudsync/conflict-resolution`](../behaviour/cloudsync/conflict-resolution.md); this document keeps the screen intent.

Purpose:

```text
Defines conflict presentation. Document 08 owns behaviour and options.
```

---

#### 22. Activity, History and Audit UX

Behaviour: specified in [`cloudsync/activity-and-audit`](../behaviour/cloudsync/activity-and-audit.md); this document keeps the rationale.

Purpose:

```text
Defines live activity, history and audit visibility.
```

---

#### 23. Notifications and Background Operation UX

Behaviour: specified in [`cloudsync/notifications-and-tray`](../behaviour/cloudsync/notifications-and-tray.md); this document keeps the rationale.

Purpose:

```text
Defines tray states and notifications.
```

---

#### 24. Provider Management UX

Behaviour: specified in [`cloudsync/provider-management`](../behaviour/cloudsync/provider-management.md); this document keeps the rationale.

Purpose:

```text
Defines the provider-agnostic Providers screen and journeys.
```

Key Decisions:

- The UI talks to provider abstractions only.
- Capability metadata drives UI behaviour.

---

#### 25. File Classification

Moved to the photo and file manager; behaviour is specified in [`photo-manager/classification`](../behaviour/photo-manager/classification.md).

Purpose:

```text
Says why CloudSync no longer classifies files, and keeps the reasoning that still holds.
```

Key Decisions:

- CloudSync only syncs accounts; it keeps its old categories, terms and tags unused until the user deletes them.
- The photo and file manager copies CloudSync's terms and user tags once, then owns them.

---

#### 26. Web UI and Shared Presentation

Behaviour: specified in [`cloudsync/web-client`](../behaviour/cloudsync/web-client.md); this document keeps the rationale.

Purpose:

```text
Defines the localhost web UI and the presentation module it shares with the Avalonia UI.
```

Key Decisions:

- The IPC client has no Avalonia or UI-thread dependency; both UIs use it unchanged.
- ViewModels, connection, navigation contract and localisation live in `AStarDev.CloudSync.Presentation`.
- Blazor Server composes the presentation graph once per circuit; daemon events reach it through the injected `post` action.

---

## Architectural Invariants

The following statements should always remain true.

```text
Only the Sync Engine mutates sync state.
```

```text
The UI never accesses persistence directly.
```

```text
Providers do not perform reconciliation.
```

```text
The Domain depends on nothing.
```

```text
Operation Queue is the heart of the daemon.
```

```text
Paths are not identities.
```

```text
Rename is a first-class operation.
```

```text
Conflicts are preferable to silent data loss.
```

```text
If AStarDev.CloudSync is doing work, that work should be observable.
```

```text
The user should never have to guess whether progress is being made.
```

---

## Final Principle

When uncertain, prefer the option that best preserves:

```text
Correctness
Observability
Recoverability
Trust
```

These values are the foundation of the AStarDev.CloudSync architecture.
