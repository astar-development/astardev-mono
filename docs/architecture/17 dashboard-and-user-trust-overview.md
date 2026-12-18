# 17 Dashboard and User Trust Overview

> **Behaviour lives in the spec.**
> The overall health, progress, pipeline stages, setup and idle states and the attention summary are specified in [`cloudsync/trust-status`](../../openspec/specs/cloudsync/trust-status/spec.md).
> This document keeps the reasoning and intent behind the dashboard.
> Where they disagree, the spec wins.

## Purpose

The dashboard is the primary user experience.
It answers four questions at a glance: is my data safe, is synchronisation healthy, is progress being made, and do I need to do anything?

## Why a Trust Dashboard, Not a Control Panel

The dashboard exists to create confidence, not to configure or browse.
It never becomes a file browser, a scope editor, a provider console or a diagnostics tool; it links to the screens that do those jobs.

## Information Hierarchy

Trust status comes first, then current progress, attention required, providers, the operation queue, current activity and recent events.
A stats strip repeats the four answers at a glance and never replaces the cards.

## Why One Overall Health

Users need one answer before details.
The health folds conflicts, errors, provider state and outstanding work into one level, from healthy to critical, with "setup required" when nothing is configured and "unknown" when the daemon cannot be reached.

## Why Never a Bare "Synchronising"

An unmeasured "synchronising" cannot be told apart from a hang.
The dashboard shows progress, throughput and time left, and says plainly when time left is still being worked out.
The pipeline stages show which part of reconciliation is running.

## Why the Dashboard Never Implies Sync Has Happened

Reporting "healthy" before anything has been reconciled would be a lie the user acts on.
So with nothing configured the dashboard asks for setup, and before the first completed reconciliation it reports active work, not health.

## Why Attention Required Is Always Visible

A section that appears only when something is wrong teaches users to ignore its absence.
Showing it with zero counts proves CloudSync looked and found nothing.

## Success Criteria

Users can immediately tell whether their data is safe, whether synchronisation is healthy, whether progress is occurring and whether action is required.
