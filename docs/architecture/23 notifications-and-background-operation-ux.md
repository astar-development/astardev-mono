# 23 Notifications and Background Operation UX

> **Behaviour lives in the specs.**
> Notification categories, preferences, aggregation, which daemon events notify, the tray icon and its menu are specified in [`cloudsync/notifications-and-tray`](../../openspec/specs/cloudsync/notifications-and-tray/spec.md).
> Closing the window to the tray is in [`cloudsync/navigation-and-shell`](../../openspec/specs/cloudsync/navigation-and-shell/spec.md).
> This document keeps the reasoning behind them.
> Where they disagree, the specs win.

## Core Principle

Notifications build trust, not noise.
Each one answers one question: what happened, what is happening, or what should I do next?

## Why CloudSync Runs in the Background

Synchronisation does not need the main window, so CloudSync keeps running from the tray and reaches the user only when something matters.

## Why the Tray Shows Trust

When the window is closed, the tray icon is the dashboard.
Its shape, tooltip and conflict badge say whether CloudSync is healthy, busy or needs the user, without opening anything.

## Why Notifications Are Rationed

Routine success does not notify, repeated events about one subject are combined, and only some completed folders are announced.
A user who is notified too often learns to ignore notifications, including the important ones.

## Why Conflicts and Expired Sign-Ins Always Notify

Both stop work until the user acts, and neither fixes itself.
Each is notified once, with a link straight to where it can be dealt with.

## Why Notifications Link to the Problem

A notification that only says "something happened" sends the user hunting.
Clicking one opens the screen, conflict or record it is about.

## Success Criteria

Users know whether CloudSync is healthy, active or needs attention without opening the application.
