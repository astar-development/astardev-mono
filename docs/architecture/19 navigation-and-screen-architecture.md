# 19 Navigation and Screen Architecture

> **Behaviour lives in the specs.**
> The destinations, advanced screens, deep links, startup screen, status bar, single instance and window lifecycle are specified in [`cloudsync/navigation-and-shell`](../../openspec/specs/cloudsync/navigation-and-shell/spec.md).
> The tray menu is in [`cloudsync/notifications-and-tray`](../../openspec/specs/cloudsync/notifications-and-tray/spec.md).
> This document keeps the reasoning and each screen's responsibility.
> Where they disagree, the specs win.

## Why Navigation Serves Trust

Navigation exists to help users understand what CloudSync is doing and whether it needs them, not to show off features.
A slim rail of destinations with the dashboard as the landing screen keeps the answer one click away.

## Screen Responsibilities

| Screen | Responsibility |
|--------|----------------|
| Dashboard | Trust and health |
| Queue | Operation visibility |
| Conflicts | Conflict resolution |
| Activity | Live execution |
| History | Completed activity |
| Audit | Proof that significant actions happened |
| Providers | Provider management |
| Classifications | The categories and terms files are grouped by, and the files behind each term |
| Search | Finding files of every account by category, term, name or size, and groups of byte-identical copies |
| Settings | Configuration |

## Why Screens Keep to Their Job

The Dashboard is not a file browser, the Queue does not resolve conflicts, Providers do not expose reconciliation, Classifications and Search do not change sync state, and Settings never changes sync state directly.
Keeping each screen to one job makes it obvious where to look and what an action there can affect.
What Classifications and Search do in detail is specified with classification.

## Why Advanced Screens Sit Under Settings

Metrics, Logs, Traces and Diagnostics help operators, not everyday users.
Placing them under Settings keeps the rail short without hiding them.

## Why Panels for Details

Conflict, provider and operation details open as panels, so the user keeps their place in the list they came from.

## Why Deep Links

A count on the dashboard or a notification should take the user straight to the thing it counts, not to a screen they then have to search.

## Why Closing Keeps CloudSync Running

Synchronisation is background work; closing the window should not stop it.
So the window closes to the tray and CloudSync exits only through an explicit exit command.

## Success Criteria

Users find operational information quickly while trusting that CloudSync keeps protecting and synchronising their data in the background.
