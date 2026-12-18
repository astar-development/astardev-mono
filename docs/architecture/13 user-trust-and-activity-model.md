# 13 User Trust and Activity Model

> **Behaviour lives in the spec.**
> How the daemon reports each job's activity, how a client picks the overall health, and what the dashboard shows are specified in [`cloudsync/trust-status`](../../openspec/specs/cloudsync/trust-status/spec.md).
> Which events notify the user is in [`cloudsync/notifications-and-tray`](../../openspec/specs/cloudsync/notifications-and-tray/spec.md).
> This document keeps the reasoning behind them.
> Where they disagree, the spec wins.

---

## Why CloudSync Is a Trust System

CloudSync does not merely move files.
It has to keep the user's trust that their data is safe, that synchronisation is healthy, that progress is being made, that problems are visible and that recovery is possible.
Correctness and trust take precedence over convenience.

## Why Every Significant State Is Visible

If the daemon knows something important, such as indexing, waiting on the provider, a conflict, a pause or an expired sign-in, the user should be able to see it.
A state the user cannot see is a state the user cannot trust.

## Why Evidence of Progress Matters

A user should never need to wonder whether CloudSync is stuck.
"Synchronising..." on its own is ambiguous; "183,442 of 702,144 items indexed, about 17 minutes left" is not.
So long-running work reports measurable progress, and waiting says what it waits for and when it will try again.

## The Questions Every Workflow Answers

For every significant workflow, the user should be able to answer:

- What is CloudSync doing?
- Why is it doing it?
- Is progress being made?
- Does it need me?
- Is my data safe?

If one of these cannot be answered, activity reporting is missing.

## Why the Daemon Owns Activity

Only the daemon knows what it has done and how fast, so it works out progress, estimates and rates, and clients show them as they are.
A client that guessed progress would disagree with the daemon and with the other client.
Clients do combine the daemon's counts into one overall health, using one fixed order so both clients agree.

## Why Conflicts Say Data Is Safe

"Sync failed" frightens users; "2 conflicts need review, nothing was discarded" tells them what happened and that their data is intact.

## Relationship to Observability

Observability serves developers and operators; activity reporting serves users.
Both come from the same daemon state, so they never tell different stories.

## Architectural Summary

The goal is not only to synchronise, but to make sure users can see that synchronisation is happening.
CloudSync should never reach a state where the daemon knows progress is being made but the user believes the system is stuck.
