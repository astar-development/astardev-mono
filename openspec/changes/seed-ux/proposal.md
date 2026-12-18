# Proposal

## Why

`seed-sync-core`, `seed-execution` and `seed-safety` moved the daemon's behaviour from `docs/architecture/` into OpenSpec specs, with the code winning over the docs.
This change seeds the user experience layer: what users see and do in the CloudSync clients (docs 13, 17, 18, 19, 20, 22, 23 and 24).
It also takes the content earlier changes left for it: the scope-selection flow of doc 06, and the conflict screens, notifications and audit screen that `seed-safety` left out.

## What Changes

- Seed specs from `13 user-trust-and-activity-model.md`, `17 dashboard-and-user-trust-overview.md`, `18 ui-architecture-theming-and-localisation.md`, `19 navigation-and-screen-architecture.md`, `20 configuration-and-onboarding-ux.md`, `22 activity-history-and-audit-ux.md`,
  `23 notifications-and-background-operation-ux.md` and `24 provider-management-ux.md`.
- Specify behaviour that clients guarantee (states, what is shown and when, what each action does), not layout, wording or look.
- Specify it once for both clients where the shared Presentation layer provides it; behaviour only the Avalonia UI has (tray, window lifecycle, desktop notifications) is marked as desktop-only.
- Each requirement describes behaviour as built and tested; where a doc and the code disagree, the code wins.
- Every doc/code conflict is listed in `design.md` for review, with the doc's claim, the code's behaviour and the evidence.
- Doc intent never built is left out of the specs.
- Trim the eight docs to rationale and point each at its spec.
- No application code changes.

## Capabilities

### New Capabilities

- `cloudsync/trust-status`: the overall trust states (healthy, working, waiting, action required, recovering), how the daemon reports activity and progress, and what the dashboard shows: trust status, progress, queue, attention required, and setup and idle states.
- `cloudsync/navigation-and-shell`: the screens and how users move between them, deep links into a screen, the status bar, and the window lifecycle: closing to the tray and explicit exit.
- `cloudsync/notifications-and-tray`: which events notify the user and how often, the tray icon's states and menu, and notifications that link straight to the screen that needs the user.
- `cloudsync/theming-and-localisation`: available themes and how one is chosen, the supported cultures, and the rule that every user-visible string is localised in every culture.
- `cloudsync/onboarding-and-settings`: first run, connecting a provider, choosing sync scopes, the first synchronisation, and the settings users can change.
- `cloudsync/provider-management`: provider and account cards, provider health, adding, reconnecting and removing an account, and multiple accounts.
- `cloudsync/activity-and-audit`: the activity, queue, history and audit screens, the dead letters on the queue screen, filtering, operation details, export, and the advanced diagnostics screens (logs, traces, metrics).

### Modified Capabilities

- `cloudsync/conflict-resolution` may gain requirements for the conflict screens that `seed-safety` left here: per-job totals while paging, the tray badge and dashboard counts, and deep links to a conflict. No existing requirement changes.

## Impact

- New specs under `openspec/specs/cloudsync/` when the change is archived.
- `docs/architecture/` docs 13, 17-20 and 22-24 are trimmed to rationale; `00 architecture-index.md` entries 13, 17-20 and 22-24 point at the specs.
- Code read to check behaviour, not changed: `AStarDev.CloudSync.Presentation` (Dashboard, Activity, History, Audit, Navigation, Notifications, Providers, Settings, SyncScopes, Theming, Localisation, Conflicts), `AStarDev.CloudSync.UI` (Onboarding, tray and window lifecycle),
  and the Daemon queries behind them, with their unit and integration tests.
- The Blazor client (doc 26) is seeded by `seed-classify-web`; this change specifies only the shared behaviour it reuses.
- `docs/architecture/UX/` holds the Word originals of docs 17-24; this change does not touch them, and what to do with them is listed as an open question in `design.md`.
- `CLAUDE.md` still calls the docs the spec until `seed-classify-web`.
