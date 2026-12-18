# 26 Web UI and Shared Presentation

> **Behaviour lives in the specs.**
> What the web client adds (localhost only, a connection per tab, routes and deep links, browser adapters) is specified in [`cloudsync/web-client`](../../openspec/specs/cloudsync/web-client/spec.md).
> The behaviour both clients share is in the UX specs, such as [`cloudsync/navigation-and-shell`](../../openspec/specs/cloudsync/navigation-and-shell/spec.md).
> This document keeps the reasoning and the design constraints behind them.
> Where they disagree, the specs win.

## Purpose

The web UI talks to the Daemon exactly as the Avalonia UI does.
The more presentation logic the two UIs share, the more a working web UI also proves the Avalonia UI.

## Why a Shared Presentation Module

`AStarDev.CloudSync.Presentation` holds the view models, connection, navigation contract, localisation and platform interfaces.
Each UI adds only views, platform adapters and composition, so a behaviour is written and tested once and both clients show the same text in every culture.
CommunityToolkit.Mvvm has no UI framework dependency, so the same view models work in Avalonia and Blazor.

## Why the IPC Client Is Used Unchanged

The IPC module has no Avalonia, dispatcher or UI-thread code, and calls event handlers on its own thread.
Marshalling events onto a UI thread is the caller's job, done through one `Action<Action> post` abstraction: Avalonia's dispatcher on the desktop, the circuit's renderer on the web.

## Why One Connection per Browser Tab

The Avalonia UI registers everything as a singleton, because one process is one user and one window.
In Blazor Server a scope is one circuit, which is one browser tab, so the shared presentation graph is registered scoped there.
Each tab then owns one daemon connection and one event subscription, exactly as one desktop instance does.
View models that subscribe without unsubscribing are collected with their circuit, and one socket per open tab is negligible for a single-user localhost site.

## Why Localhost Only

The web UI exposes the same control over the user's files as the desktop client, with no sign-in of its own.
Binding to the loopback address keeps it reachable only from the user's own machine.

## Why Platform Adapters

Saving a file, opening a link, picking a folder and showing a thumbnail work differently in a browser.
Shared view models depend only on interfaces; each UI supplies its own implementation, so neither UI's needs leak into shared code.

## What Stays Desktop-Only

The application shell and single-instance lock, the tray, desktop notifications, onboarding and the theme implementation stay in `AStarDev.CloudSync.UI`.

## Design Constraints

These are enforced by NetArchTest rather than specified as behaviour:

- Presentation must not depend on Avalonia, ASP.NET Core, the UI or the Web projects.
- Web must not depend on Avalonia, the UI, Daemon, Persistence, SyncEngine, Classification, Ports, OneDrive or the fake provider.
- UI must not depend on ASP.NET Core or Web; IPC must not depend on Avalonia, ASP.NET Core, Presentation or Web.
- Presentation and Web have their own log event id ranges.

## Related Documents

- 07 Daemon and UI IPC Contract.
- 11 Solution Structure and Module Boundaries.
- 15 Architecture Testing and Governance.
- 18 UI Architecture, Theming and Localisation.
- 19 Navigation and Screen Architecture.
