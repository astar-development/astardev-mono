# 22 Activity, History and Audit UX

> **Behaviour lives in the spec.**
> The Activity, Queue, History and Audit screens, operation details, export and the diagnostics screens are specified in [`cloudsync/activity-and-audit`](../../openspec/specs/cloudsync/activity-and-audit/spec.md).
> What the event journal records is in [`cloudsync/observability`](../../openspec/specs/cloudsync/observability/spec.md).
> This document keeps the reasoning behind them.
> Where they disagree, the spec wins.

## Core Principle

Users never need to guess what CloudSync has done.
Significant actions are visible, discoverable and explainable.

## Why Three Views

- Activity answers "what is happening now?"
- History answers "what happened?"
- Audit answers "can I prove it happened?"

Each question needs a different shape of answer: a live list, a filterable record of finished operations, and a journal of significant decisions.

## Why Audit Is Its Own Destination

Audit serves accountability, not troubleshooting, so it is a peer of Activity and History rather than a tab inside History.

## Why History Is Ordered by Finish Time

Users look for "what just happened", so the most recently finished operation comes first, dated by when it finished rather than when it was queued.

## Why Filtering and Export

A long record is only useful if the user can narrow it, by provider, type, status, date and path.
Export lets users hand the record to support or keep it for themselves.

## Why Details Open in Place

Inspecting an operation should not lose the list the user was working through.

## Why Retention Is Configurable

Keeping the audit trail favours accountability; disk space and privacy favour pruning.
The user chooses how many days to keep.

## Not Built

Provider events (sign-in changes, reconnections, configuration and scope changes) are not recorded in History or Audit.

## Key Principle

If CloudSync performs a significant action, users can find evidence of it later.
