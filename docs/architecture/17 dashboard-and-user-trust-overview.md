# 17 Dashboard and User Trust Overview

## Purpose

Defines the CloudSync main dashboard. The dashboard is the primary user experience and answers four questions:

```text
Is my data safe?
Is synchronisation healthy?
Is progress being made?
Do I need to do anything?
```

## Design Principles

```text
Correctness
    ↓
Observability
    ↓
Recoverability
    ↓
User Trust
```

The UI exists to create confidence, not merely display activity.

## Trust-First Design

CloudSync is a trust system. The dashboard continually answers: can I trust CloudSync with my data right now?

## Information Hierarchy

1. Trust Status
2. Current Progress
3. Attention Required
4. Providers
5. Operation Queue
6. Current Activity
7. Recent Events

## Shell and Layout

The window is a slim icon rail on the left, the dashboard in the content area and a permanent status bar at the bottom. The dashboard opens with a stats strip, then the cards in information hierarchy order.

```text
Stats strip : overall status | providers | queue running | conflicts
Cards       : Trust Status, Sync Progress, Providers, Queue, Attention Required, Current Activity, Recent Events
```

The strip repeats the answers to the four questions at a glance and never replaces the cards. Per-account storage, counts and activity are not shown until the IPC carries them.

## Primary Dashboard Wireframe

```text
CloudSync                                                    Settings

✅ YOUR DATA IS SAFE
All selected sync scopes are synchronised.
No action required.

Last successful reconciliation : 14:32:11
Last provider poll             : 14:32:58
Last queue activity            : 14:33:02

SYNC PROGRESS
183,442 / 702,144 items checked
Phase               : Building remote state
Checking speed      : 4,232 items/sec
Estimated Remaining : 17 minutes

PROVIDERS
OneDrive - Healthy

QUEUE
Pending   : 1,245
Running   : 8
Completed : 181,223
Failed    : 0

ATTENTION REQUIRED
Conflicts : 1
Errors    : 0
Warnings  : 2

CURRENT ACTIVITY
Download: Documents/Architecture/Design.md
Upload: Photos/2026/Holiday/Image123.jpg
Rename: ProjectA -> ProjectArchive

RECENT EVENTS
Queued sync jobs completed
A cloud item was renamed
Folder changes checked
Selected folders updated
```

## Trust Status Card

The most important component in the application. Health states: Healthy, Active, Degraded, Attention Required and Critical.

## Formal Health Model

```text
SyncHealth = Healthy | Active | Degraded | AttentionRequired | Critical | SetupRequired
```

## Progress Visibility

Never show only "Synchronising". Always show measurable progress, throughput and estimated remaining time whenever possible.

## Reconciliation Visibility

Expose pipeline stages:

- Check Local Files
- Check Cloud Files
- Build Known State
- Analyse Changes
- Generate Operations
- Execute Queue

## Setup And Idle States

The dashboard never implies sync has happened when it has not.

- No account connected: health is `SetupRequired`, a notice asks the user to connect an account and the progress card is hidden.
- Account connected, no folder selected: health is `SetupRequired`, a notice asks the user to choose folders and the progress card is hidden. Both notices link to the Providers screen, so the dashboard still configures nothing itself.
- Folders selected, no sync run yet: all six stages are Pending and none is current; health is `Active`, not `Healthy`.
- Healthy is reported only after a reconciliation has completed.

## Queue Visibility

The operation queue is the heart of the daemon and is always summarised on the dashboard.

## Attention Required

Always visible, even when all counts are zero.

## Dashboard Exclusions

- No file browser
- No sync scope configuration
- No detailed provider configuration
- No advanced diagnostics

## Architecture Alignment

If CloudSync is doing work, that work should be visible. The dashboard is a trust dashboard rather than a control panel.

## Success Criteria

Users can immediately determine whether their data is safe, whether synchronisation is healthy, whether progress is occurring and whether action is required.
