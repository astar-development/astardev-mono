# Tasks

## 1. Review conflicts

- [x] 1.1 Walk the user through design.md Conflicts for Review U1-U13 and the Open Question on `docs/architecture/UX/`, and record each decision in design.md; verify every entry has a recorded decision
- [x] 1.2 Raise a GitHub issue for each follow-up the user wants (none wanted: every entry accepted) and act on the `UX/` decision; verify each issue exists

## 2. Verify specs against tests

- [x] 2.1 Map every `cloudsync/trust-status` and `cloudsync/navigation-and-shell` scenario to a test (`ActivityTrackerShould`, `DashboardSnapshotQueryShould`, UI `DashboardViewModelShould`, `SyncHealthPresentationShould`, UI `ActivityViewModelShould`, `MainViewModelShould`,
  `NavigationServiceShould`,
  `ScreenRegistrationShould`, `StartupMessagesViewModelShould`, `ConnectionViewModelShould`, `StatusBarViewModelShould`, `InstanceStartupShould`, `TrayLifecycleShould`); record the mapping in design.md Test Evidence and verify the mapped classes pass with
  `dotnet test --project <project> --filter-class "<class>"`
- [x] 2.2 Map every `cloudsync/notifications-and-tray` and `cloudsync/theming-and-localisation` scenario to a test (`NotificationServiceShould`, `DaemonNotificationBridgeShould`, `DesktopNotificationShould`, `TrayStateShould`, `TrayConflictBadgeShould`, `TraySyncPauseShould`, `ThemeServiceShould`,
  `ThemeDictionariesShould`, `LocalisationServiceShould`, `LocalisationCatalogueShould`, `CultureServiceShould`, `NoPlaceholderTextShould`); record and verify the same way
- [x] 2.3 Map every `cloudsync/onboarding-and-settings` and `cloudsync/provider-management` scenario to a test (`OnboardingViewModelShould`, `FolderTreeViewModelShould`, `ScopeSelectionViewModelShould`, `SettingsViewModelShould`, `ProvidersViewModelShould`, `ProviderCardViewModelShould`,
  `AddProviderViewModelShould`, `ConnectViewModelShould`, `AccountsViewModelShould`, `RemoveProviderViewModelShould`, `ProviderErrorViewModelShould`, `ProvidersUiShould`); record and verify the same way
- [x] 2.4 Map every `cloudsync/activity-and-audit` scenario and the `cloudsync/conflict-resolution` delta to a test (UI `ActivityViewModelShould`, `QueueViewModelShould`, `DeadLetterRowViewModelShould`, `DeadLetterDetailsShould`, `HistoryViewModelShould`, `AuditViewModelShould`,
  `OperationDetailsViewModelShould`,
  both `ExportCommandShould`, the diagnostics view model tests, `ConnectionViewModelShould`, `ConflictsViewModelShould`); record and verify the same way
- [x] 2.5 List scenarios with no test in design.md as gaps, and correct any scenario the code or a test contradicts; verify `openspec validate seed-ux --strict` passes

## 3. Trim docs to rationale

- [x] 3.1 Trim `13 user-trust-and-activity-model.md` and `17 dashboard-and-user-trust-overview.md` to rationale (why trust is the product, why the daemon owns progress, why attention is always visible), pointing at `cloudsync/trust-status`; verify no state list, health order or wireframe
  numbers remain
- [x] 3.2 Trim `18 ui-architecture-theming-and-localisation.md` and `19 navigation-and-screen-architecture.md` to rationale, pointing at `cloudsync/theming-and-localisation` and `cloudsync/navigation-and-shell`; verify the destination list and theme and language lists are gone or marked not
  normative
- [x] 3.3 Trim `20 configuration-and-onboarding-ux.md`, `23 notifications-and-background-operation-ux.md` and `24 provider-management-ux.md` to rationale, pointing at `cloudsync/onboarding-and-settings`, `cloudsync/notifications-and-tray` and `cloudsync/provider-management`; verify no step
  list or health enum remains
- [x] 3.4 Trim `22 activity-history-and-audit-ux.md` to rationale, pointing at `cloudsync/activity-and-audit`; verify the History ordering and Audit rules are gone
- [x] 3.5 Update `00 architecture-index.md` entries 13, 17-20 and 22-24 to point at the specs, and verify every trimmed doc keeps lines under 300 characters with `dotnet test --project tests/AStarDev.Repository.TestsArchitecture`

## Workflow follow-up

- Archive the change once conflicts and trimmed docs are approved, then verify that the spec links in the docs resolve.
- Start `seed-classify-web` (docs 25, 26 and the `CLAUDE.md` repoint), which also takes the Classifications and Search screens.
