# 20 Configuration and Onboarding UX

> **Behaviour lives in the specs.**
> First run, the onboarding steps, choosing folders, and what settings can change are specified in [`cloudsync/onboarding-and-settings`](../behaviour/cloudsync/onboarding-and-settings.md).
> Which folders a sync job covers is in [`cloudsync/sync-scopes`](../behaviour/cloudsync/sync-scopes.md), and adding or removing accounts in [`cloudsync/provider-management`](../behaviour/cloudsync/provider-management.md).
> This document keeps the reasoning behind them.
> Where they disagree, the specs win.

## UX Principles

- Trust before automation.
- Explicit rather than implicit configuration.
- Visible consequences.
- Predictability over convenience.

## Why Nothing Syncs Before the User Confirms

Moving or deleting files the user did not expect destroys trust at the first step.
So onboarding walks from welcome, through connecting an account and choosing folders, to a review of the provider, local folder, folders chosen and drive figures, and synchronisation starts only when the user confirms that review.

## Why Folders Are Chosen Explicitly

Nothing is synchronised until the user picks folders.
The folder tree loads on demand, so a large drive opens quickly, and shows partly selected parents, so the user can see what a choice covers.

## Why Settings Are Grouped

Settings are split into General, Providers, Synchronisation, Appearance, Notifications and Advanced, so each change sits where a user expects it and impactful options are not buried.
Values come from the daemon, and a value the daemon refuses is shown with its reason rather than silently kept.

## Configuration Rules

- Explain consequences.
- Avoid internal terminology.
- Never hide impactful behaviour.
- Always say what happens next.

## Not Built

Moving the sync root to another location through a guided workflow is not built; the local folder is chosen when the job is created.

## Key Principle

Every configuration action makes the resulting synchronisation more predictable.
