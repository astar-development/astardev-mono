# Design

## Context

See proposal.md - Why.
Docs 13, 17, 18, 19, 20, 22, 23 and 24 were compared with `AStarDev.CloudSync.Presentation` (Dashboard, Activity, Queue, History, Audit, Exports, Diagnostics, Navigation, Notifications, Providers, Settings, SyncScopes, Theming, Localisation, Connection),
`AStarDev.CloudSync.UI` (Home, Tray, Notifications, Onboarding, Theming) and the Daemon's activity and dashboard queries, with the tests of `Presentation.TestsUnit`, `UI.TestsUnit` and `Daemon.TestsUnit`.
Same rule as the earlier layers: the specs describe the code as built, and each disagreement is listed under Conflicts for Review.

## Goals / Non-Goals

**Goals:**
- Every SHALL in the seven new specs and the conflict-resolution delta is true of the code today.
- Every doc/code disagreement found is listed with evidence for a per-item decision.
- The eight docs keep only rationale and screen intent.

**Non-Goals:**
- Fixing any conflict found.
- Layout, wording, colours and glyphs: they change freely and are covered by view tests, not specs.
- The Classifications and Search screens: they belong to `seed-classify-web` (doc 25) with the classification behaviour they show.
- The Blazor client (doc 26): `seed-classify-web` specifies what it adds to the shared Presentation behaviour.
- Conflict resolution rules, already in `cloudsync/conflict-resolution`; this change adds only the client counting and deep links `seed-safety` left here.

## Decisions

### Specify client guarantees, not screens
A requirement states what the user can rely on (what is shown, when, what an action sends, what happens on failure), never where it sits or how it looks.
Layout tests such as `QueueViewLayoutShould` stay as tests without a spec scenario.

### Shared behaviour once, desktop-only behaviour marked
Presentation view models serve both clients, so their behaviour is specified without naming a client.
Tray, window lifecycle, single instance, desktop notifications, onboarding and themes exist only in the Avalonia client, so their requirements say "desktop".

### Queue and diagnostics screens go with activity and audit
The proposal listed seven capabilities; the Queue screen (dead letters, resolve all) and the advanced diagnostics screens were not named.
They are screens for looking at work done or in progress, so they join `cloudsync/activity-and-audit` rather than adding two small capabilities.

### Health is derived by the client
The daemon sends counts and states; the client applies the documented order to pick one overall health (see U1).
The spec records the order so both clients agree.

## Conflicts for Review

**U1 - The client derives overall health (info).**
Doc 13: the daemon owns activity state and the UI does not infer it.
Code: the daemon reports activity states, counts and provider health; Presentation's `DashboardSnapshot.HealthOf` picks the overall health from them.
Activity progress and estimates are never computed by the client, as the doc requires.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**U2 - No "Recovering" trust state (low).**
Doc 13 lists five trust states: healthy, working, waiting, action required and recovering.
Code: activities are initial indexing, working, waiting or healthy, with action-required and sign-in-required flags; queue recovery at startup shows only as a startup step.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**U3 - Health model has "Unknown" (info).**
Doc 17's `SyncHealth` has six values; code adds `Unknown` for a down link or no snapshot yet, shown in a neutral colour.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**U4 - Themes and languages differ from doc 18 (low).**
Doc 18: languages en-GB, en-US, es-ES and it-IT; a High Contrast theme.
Code: en-GB and es-ES only; themes System, Dark, Light, Hacker and Purple Unicorn, with no High Contrast.
Proposed: accept code; doc keeps them as future intent only if marked as not built.
Decision (user, 2026-12-18): accept code; no follow-up.

**U5 - No guided change of the sync root (low).**
Doc 20: users change the sync root location through a guided workflow with safety checks.
Code: no such workflow was found; the local folder is chosen when the job is created.
Proposed: accept code, or raise a feature.
Decision (user, 2026-12-18): accept code; no follow-up.

**U6 - Root files cannot be selected (known).**
Doc 20 lists root files among selectable scopes; scopes are folders only, already decided as `seed-execution` E9.
No new follow-up.
Decision (user, 2026-12-18): already decided as `seed-execution` E9; no follow-up.

**U7 - Removal never cleans up local files (low).**
Doc 24: removal offers optional local cleanup.
Code: removal says local and remote files are kept and how to recover; there is no cleanup option.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**U8 - Provider events are not in History or Audit (low).**
Doc 22: authentication changes, reconnections, configuration changes and scope changes appear in history.
Code: History lists finished operations only; the journal holds conflict, duplicate-removal and tag-removal entries, not provider events.
Proposed: accept code, or raise a feature to journal provider events.
Decision (user, 2026-12-18): accept code; no follow-up.

**U9 - Tray shows six trust levels, not four (info).**
Doc 23: Healthy, Active, Attention Required and Critical.
Code: the tray uses every trust level, adding Degraded and Unknown, each with its own icon shape and tooltip.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**U10 - Scope completions are thinned (info).**
Doc 13 notifies on each sync scope completing; code notifies only the first of every ten completed scopes and stays quiet for muted accounts.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**U11 - Doc 17 says per-account figures are not shown (info).**
Doc 17: per-account storage, counts and activity are not shown until the IPC carries them.
Code: Providers and Dashboard show each account's insights and running operations against its limit.
Proposed: accept code; the doc sentence is out of date.
Decision (user, 2026-12-18): accept code; no follow-up.

**U12 - Test name says nine destinations (info, cleanup).**
`MainViewModelShould.expose_nine_primary_destinations` asserts ten destinations, matching doc 19.
Proposed: accept; optionally rename the test.
Decision (user, 2026-12-18): accept; no rename. No follow-up.

**U13 - Behaviour in code that no doc describes (info).**
Specified from code: single desktop instance; startup messages and timeout; stopping and restarting the daemon from Settings; per-account concurrency and shared extra operations; muting folder-scanned notifications per account; the keyring-unavailable explanation; the Graph 409 explanation on
dead letters; resolving every dead letter with a re-asked count; CSV export; the in-app list of the newest 100 notifications; the 5-minute aggregation window.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

## Open Question

`docs/architecture/UX/` holds Word originals of docs 17-24 (`01 Dashboard and User Trust Overview.docx` to `08 Provider Management UX v2.docx`).
Once the docs are trimmed, they disagree with both the specs and the docs.
Options: delete them, move them to the knowledge base as history, or keep them unchanged with a note that they are superseded.
Decision (user, 2026-12-18): keep them unchanged and add `docs/architecture/UX/README.md` saying they are superseded by the specs and docs.

## Test Evidence

Prefixes: `UI:` `AStarDev.CloudSync.UI.TestsUnit`, `Pr:` `Presentation.TestsUnit`, `D:` `Daemon.TestsUnit`.
All mapped classes passed on 2026-12-18: 660 tests across these 3 projects (UI 243, Presentation 378, Daemon 39).
**GAP** marks a scenario no test proves.

### cloudsync/trust-status

| Scenario | Test |
| - | - |
| Crawl progress | D: `ActivityTrackerShould.report_progress_and_eta_for_a_crawl` |
| Unknown total | D: `ActivityTrackerShould.report_no_percent_or_eta_when_the_total_is_unknown` |
| Client renders as reported | UI: `ActivityViewModelShould.render_daemon_progress_without_calculating_it` |
| Several scopes | D: `ActivityTrackerShould.combine_every_scope_into_one_job_eta` |
| Stall then burst | D: `ActivityTrackerShould.move_the_eta_within_a_minute_of_a_stall_then_a_burst` |
| Rate limited | D: `ActivityTrackerShould.report_waiting_with_retry_seconds_when_rate_limited`, `show_no_eta_while_waiting_and_resume_it_after_the_wait` |
| Sign-in refused | D: `ActivityTrackerShould.require_a_new_sign_in_when_a_failed_job_s_account_was_refused`, `stop_requiring_a_new_sign_in_once_the_job_no_longer_fails` |
| Conflict waiting (health order) | **GAP**: dashboard tests pass the health in; no test derives it from a snapshot |
| Before the first sync (health active) | **GAP (partial)**: D: `DashboardSnapshotQueryShould.report_ready_with_no_stage_before_any_sync_has_run` covers the snapshot, not the derived health |
| Link down | UI: `DashboardViewModelShould.show_disconnected_when_the_daemon_link_is_down`, `not_be_idle_while_the_daemon_link_is_down` |
| Each state distinct | Pr: `SyncHealthPresentationShould.give_each_state_its_own_icon`, `expose_icon_and_text_for_every_state` |
| No rate yet | UI: `DashboardViewModelShould.hide_speed_and_time_left_until_the_daemon_has_a_rate`, `say_the_time_left_is_being_worked_out_while_work_is_outstanding_and_no_rate_is_known`, `never_show_a_bare_synchronising_state` |
| First run | UI: `DashboardViewModelShould.show_every_stage_as_pending_and_none_as_current_before_any_sync_has_run` |
| No account | UI: `DashboardViewModelShould.ask_for_setup_instead_of_showing_sync_progress`, `open_providers_from_the_setup_notice` |
| Idle | UI: `DashboardViewModelShould.collapse_to_an_up_to_date_summary_when_idle`, `say_how_long_ago_the_newest_check_was`, `stay_idle_while_only_failed_operations_remain` |
| No problems | UI: `DashboardViewModelShould.always_show_attention_required` |
| Conflict link | UI: `DashboardViewModelShould.deep_link_the_conflict_count_to_conflicts`, `show_the_live_conflict_count_and_follow_it_as_conflicts_come_and_go` |

### cloudsync/navigation-and-shell

| Scenario | Test |
| - | - |
| Landing | UI: `MainViewModelShould.land_on_the_dashboard_with_its_rail_entry_selected`, `expose_nine_primary_destinations` |
| Choosing a destination | UI: `MainViewModelShould.navigate_when_a_rail_entry_is_selected` |
| Opening Logs | UI: `MainViewModelShould.follow_a_deep_link_and_keep_settings_selected_for_an_advanced_screen`, `offer_a_way_back_to_settings_from_an_advanced_screen_only` |
| Link to an operation | Pr: `HistoryViewModelShould.open_the_operation_of_a_deep_link_once_loaded`; UI: `NavigationServiceShould.deep_link_to_a_screen_with_a_target` |
| Unknown screen | UI: `NavigationServiceShould.fail_and_stay_put_for_a_screen_that_is_not_registered` |
| Daemon starting | UI: `StartupMessagesViewModelShould.hold_each_step_until_its_minimum_display_has_passed`, `end_on_the_connected_message_and_stop_following_the_daemon` |
| Timeout | UI: `MainViewModelShould.say_the_daemon_cannot_be_reached_once_startup_has_timed_out`; Pr: `ConnectionViewModelShould.time_out_startup_when_no_connect_happens_within_the_startup_timeout` |
| Link down (status bar) | Pr: `StatusBarViewModelShould.show_disconnected_when_the_daemon_link_is_down` |
| Second start | UI: `InstanceStartupShould.exit_successfully_when_another_instance_took_over`, `fail_when_single_instance_cannot_be_enforced` |
| Window closed | UI: `TrayLifecycleShould.hide_instead_of_exit_when_the_window_closes` |
| Exit | UI: `TrayLifecycleShould.exit_only_from_the_exit_command` |

### cloudsync/notifications-and-tray

| Scenario | Test |
| - | - |
| Defaults | UI: `NotificationServiceShould.notify_conflicts_and_errors_but_not_completion_by_default` |
| Routine success | UI: `NotificationServiceShould.not_notify_routine_success`, `DaemonNotificationBridgeShould.not_notify_for_routine_activity_changes` |
| Repeat within the window | UI: `NotificationServiceShould.aggregate_repeated_events`, `not_aggregate_events_about_different_subjects` |
| After the window | UI: `NotificationServiceShould.notify_again_once_the_aggregation_window_has_passed` |
| Conflict detected | UI: `DaemonNotificationBridgeShould.notify_once_for_a_conflict_detected_and_deep_link_to_it` |
| Many scopes complete | UI: `DaemonNotificationBridgeShould.notify_only_the_first_of_every_ten_completed_scopes`, `stay_quiet_and_not_count_completed_scopes_of_a_muted_account` |
| Expired sign-in | UI: `DaemonNotificationBridgeShould.notify_once_per_account_whose_sign_in_expired_until_it_signs_in_again` |
| Clicked | UI: `DesktopNotificationShould.open_the_target_when_the_desktop_notification_is_clicked` |
| Dismissed | UI: `DesktopNotificationShould.not_open_anything_when_the_desktop_notification_closes_unclicked` |
| Conflicts waiting | UI: `TrayConflictBadgeShould.show_the_conflicts_already_waiting`, `follow_conflicts_as_they_are_detected_and_resolved`; `TrayStateShould.word_the_conflicts_in_the_tooltip_for_their_count` |
| Shape, not only colour | UI: `TrayStateShould.draw_a_different_icon_shape_for_every_state`, `use_a_different_tooltip_for_every_state` |
| Paused | UI: `TraySyncPauseShould.show_paused_and_enable_only_resume_when_the_daemon_reports_a_pause` |
| Daemon unreachable | UI: `TraySyncPauseShould.tell_the_user_when_the_daemon_cannot_be_reached` |

### cloudsync/theming-and-localisation

| Scenario | Test |
| - | - |
| Theme list | UI: `ThemeServiceShould.offer_system_then_cloudsyncs_four_themes` |
| Missing key | UI: `ThemeDictionariesShould.give_every_theme_the_same_keys_as_dark_so_a_new_theme_is_only_a_folder` |
| Switch to Spanish | Pr: `LocalisationServiceShould.switch_the_texts_to_the_chosen_language`, `switch_the_culture_with_the_language`; `QueueViewModelShould.rebuild_the_texts_when_the_language_changes_keeping_the_chosen_resolution` |
| Language without texts | Pr: `LocalisationServiceShould.switch_to_the_default_language_for_a_language_without_texts` |
| Missing translation | Pr: `LocalisationServiceShould.fall_back_to_the_default_language_for_a_missing_key` |
| Missing everywhere | Pr: `LocalisationServiceShould.return_the_marked_key_when_no_language_has_it`; UI: `NoPlaceholderTextShould.not_appear_in_any_localisation_value` |
| Yesterday's time | Pr: `CultureServiceShould.show_the_date_beside_the_time_only_when_the_value_is_not_today` |
| Size | Pr: `CultureServiceShould.show_bytes_in_the_largest_binary_unit_with_one_decimal_above_bytes` |

### cloudsync/onboarding-and-settings

| Scenario | Test |
| - | - |
| No account | UI: `OnboardingViewModelShould.show_itself_on_first_run_when_no_account_exists`, `stay_hidden_when_an_account_exists` |
| Skipped | UI: `OnboardingViewModelShould.close_without_sending_anything_when_skipped` |
| No scope chosen | UI: `OnboardingViewModelShould.not_leave_the_scope_step_without_a_scope_and_a_local_folder` |
| Before review | UI: `OnboardingViewModelShould.not_start_synchronisation_before_review_is_confirmed` |
| Job rejected | UI: `OnboardingViewModelShould.stay_on_review_and_say_why_when_the_daemon_rejects_the_job` |
| Partial parent | Pr: `FolderTreeViewModelShould.show_a_parent_as_partially_selected_when_a_descendant_is_selected` |
| Exclusion | Pr: `FolderTreeViewModelShould.let_a_child_be_excluded_from_an_inherited_selection` |
| Job exists | Pr: `ScopeSelectionViewModelShould.add_or_remove_the_scope_at_once_when_a_job_exists`, `send_every_tick_when_ticks_follow_each_other_quickly` |
| Rejected change | Pr: `ScopeSelectionViewModelShould.show_the_reason_and_reload_when_the_daemon_rejects_a_scope_change` |
| Daemon unreachable | Pr: `SettingsViewModelShould.keep_the_defaults_and_report_when_the_daemon_is_unreachable` |
| Retention rejected | Pr: `SettingsViewModelShould.show_the_daemon_message_and_apply_nothing_when_a_value_is_rejected`, `send_changed_retention_to_the_daemon` |
| Concurrency refused | Pr: `SettingsViewModelShould.go_back_to_the_stored_concurrency_when_the_daemon_refuses_it` |
| Stop confirmed | Pr: `SettingsViewModelShould.ask_for_confirmation_before_stopping_the_daemon_and_send_nothing_yet`, `stop_the_daemon_once_confirmed` |

### cloudsync/provider-management

| Scenario | Test |
| - | - |
| Two accounts | Pr: `ProvidersViewModelShould.list_multiple_accounts_independently` |
| Running count | Pr: `ProvidersViewModelShould.show_each_accounts_running_count_against_its_limit_and_follow_the_queue` |
| Expired sign-in while running | Pr: `ProvidersViewModelShould.keep_warning_and_expired_sign_in_ahead_of_syncing_while_the_account_runs` |
| Expired sign-in (card) | Pr: `ProviderCardViewModelShould.not_offer_pause_while_sign_in_is_expired`, `AccountsViewModelShould.offer_reconnect_when_reauthentication_is_required` |
| Sign-in fails | Pr: `AddProviderViewModelShould.stay_on_authenticate_and_show_the_failure_when_sign_in_fails` |
| Keyring unavailable | Pr: `ConnectViewModelShould.explain_when_the_keyring_is_unavailable` |
| Renew | Pr: `ProvidersViewModelShould.renew_sign_in_from_the_warning` |
| Cancelled removal | Pr: `RemoveProviderViewModelShould.leave_the_account_alone_when_cancelled`, `explain_that_files_are_kept_and_how_to_recover` |
| Error with a code | Pr: `ProviderErrorViewModelShould.show_the_error_code_and_link`, `show_the_correlation_id_from_the_daemon` |
| Provider name in a view | UI: `ProvidersUiShould.keep_provider_specific_names_out_of_the_provider_view_models_and_views` |

### cloudsync/activity-and-audit

| Scenario | Test |
| - | - |
| Waiting job | UI: `ActivityViewModelShould.show_waiting_with_the_retry_seconds_and_what_needs_the_user` |
| Queue empties | UI: `ActivityViewModelShould.follow_the_queue_and_say_so_when_it_empties` |
| Shown again | UI: `ActivityViewModelShould.leave_its_rows_alone_while_hidden_and_show_the_latest_queue_when_opened` |
| Before the first report | Pr: `QueueViewModelShould.show_no_count_before_the_daemon_has_reported` |
| Unrecognised error | Pr: `DeadLetterRowViewModelShould.show_unrecognised_text_unchanged_without_a_link` |
| Retry | Pr: `DeadLetterDetailsShould.close_when_its_operation_is_retried_or_ignored_even_if_more_pages_remain` |
| Count changed | Pr: `QueueViewModelShould.ask_again_with_the_new_count_when_the_daemon_refuses_a_changed_count` |
| Filter by day | Pr: `HistoryViewModelShould.filter_by_the_local_days_the_list_shows` |
| Older entries | Pr: `AuditViewModelShould.load_older_entries_below_those_shown_until_none_remain`; D: `AuditQueryShould.prune_entries_older_than_the_retention` |
| Open details | UI: `OperationDetailsViewModelShould.open_without_navigating_away` |
| Dismissed | UI: `ExportCommandShould.write_nothing_when_the_user_dismisses_the_dialog`; Pr: `ExportCommandShould.ask_the_daemon_nothing_when_the_sink_does_not_fetch` |
| Metrics | Pr: `MetricsViewModelShould.ask_for_the_last_hour` |

### cloudsync/conflict-resolution (delta)

| Scenario | Test |
| - | - |
| Conflict beyond the loaded pages | Pr: `ConnectionViewModelShould.count_a_detected_conflict_beyond_the_loaded_pages_without_listing_it_and_not_count_a_resolution_twice` |
| Next page | Pr: `ConflictsViewModelShould.load_the_next_page_of_each_job_after_the_conflicts_shown` |
| Notification link | Pr: `ConflictsViewModelShould.show_the_detail_of_the_conflict_a_deep_link_names`; UI: `DaemonNotificationBridgeShould.notify_once_for_a_conflict_detected_and_deep_link_to_it` |

### Gaps

Follow-ups for the user to decide; none changes the specs:
- The overall health order (setup required, critical, attention required, degraded, active, healthy) is not tested from a snapshot; `DashboardSnapshot.HealthOf` has no direct test.

## Risks / Trade-offs

- [UI specs churn with every screen change] -> requirements state guarantees, not layout, and are kept to what tests already prove.
- [Seven capabilities make a large review] -> the conflict list is short and mostly info; doc trims are mechanical once decisions are made.

## Migration Plan

Documentation only; archive after review, rollback is reverting the commit.
