# Design

## Context

See proposal.md - Why.
Docs 08, 10, 12 and 21, the doc 07 conflict workflow and the doc 01 routed content were compared with `AStarDev.CloudSync.SyncEngine` (`ConflictResolution`, `Telemetry`, `Crawling/CrawlProgressThrottle`, `LocalFiles`), `AStarDev.CloudSync.Errors`, `AStarDev.CloudSync.Observability`,
the conflict, journal, telemetry and database code in Persistence, the conflict, recovery and health code in the Daemon, and the Conflicts view models in Presentation.
Same rule as the earlier layers: the specs describe the code as built, and each disagreement is listed under Conflicts for Review.

## Goals / Non-Goals

**Goals:**
- Every SHALL in the three new specs is true of the code today.
- Every doc/code disagreement found is listed with evidence for a per-item decision.
- Docs 08, 10, 12 and 21 keep only rationale; doc 07 loses its conflict workflow.

**Non-Goals:**
- Fixing any conflict found.
- Repeating behaviour already specified: retries, back-off, dead letters and crash recovery (`cloudsync/operation-execution`),
  provider error translation and cancellation (`cloudsync/cloud-provider`), IPC failure replies (`cloudsync/daemon-ipc`), conflict detection itself (`cloudsync/reconciliation`).
- Screen layout, wording, notifications and the dashboard's attention section (docs 21 and 23): they belong to `seed-ux`.
  The conflict spec keeps only the guarantees a client must give: confirmation before sending, and keep both promoted without relying on colour.
- The audit screen and its retention setting UI (doc 22): `seed-ux`. The journal's storage guarantees are specified here.
- Operational dashboards in doc 12: they are views over the metrics, not daemon behaviour.

## Decisions

### Three capabilities, one per doc family
Conflict handling (08, 21, 07 workflow), error handling (10) and observability (12) change for different reasons and are tested by different suites, so each gets its own capability.
Alternative considered: one `safety` capability, rejected as too broad to review.

### Health checks live with what they report on
The provider health check (degraded when an account needs a new sign-in) and the database health check (unhealthy in recovery mode) are specified in `cloudsync/error-recovery`, next to the states they report, not in observability.

### Coding conventions are not specified
Doc 10's "failure is a value" and "no try/catch" rules are coding conventions kept in `CLAUDE.md`, not behaviour; see S10.

### Routing of earlier content
| Content | Goes to |
| - | - |
| Doc 01: conflict lifecycle (resolved conflicts deleted, deferred stay) | `cloudsync/conflict-resolution` (resolved and defer requirements) |
| Doc 01: event journal | `cloudsync/observability` (event journal requirement) |
| Doc 07: Conflict Workflow and Conflict Contract | `cloudsync/conflict-resolution` (detected, listed, many-with-one-choice requirements) |

## Conflicts for Review

**S1 - `Resolved` and `Ignored` conflict statuses are never stored (low, cleanup).**
Doc 01 and doc 08 describe conflicts moving to resolved.
Code: a resolved conflict is deleted (`ConflictStore.RemoveAsync`), and migration `RemoveSettledConflicts` deleted any `Resolved` or `Ignored` rows; nothing sets `Ignored`, and `Resolved` exists only in memory for the journal and event.
Spec: conflicts are open or deferred while stored; resolved ones are removed.
Proposed follow-up: remove the unused `Ignored` value (and `Resolved`, if the journal can take the choice alone), or accept.
Decision (user, 2026-12-18): accept code; no follow-up.

**S2 - Four conflict types, not three categories (info).**
Doc 08 has concurrent modification, rename and delete conflicts.
Code: `CreateCreate`, `ModifyModify`, `RenameRename` and `KeepDelete` (already in `cloudsync/reconciliation`).
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**S3 - Keep local and keep remote overwrite the other version (medium).**
Doc 08 rule 2: a decision must be reversible where practical.
Doc 21: resolving a conflict never destroys the alternative version immediately.
Code: only keep both keeps both; keep local uploads over the remote file and keep remote downloads over the local one, with no local copy kept.
OneDrive's own version history may hold the remote version; nothing keeps the overwritten local version.
Spec: as built.
Proposed: accept code and soften the doc rationale, or raise a feature to keep a recoverable copy (for example, move the losing local file to the trash).
Decision (user, 2026-12-18): accept code; correct docs 08 and 21 to say only keep both preserves both versions, and keep local or keep remote replaces the other side. No follow-up.

**S4 - Expired sign-in does not pause the account (medium).**
Doc 10: authentication expired means pause the provider, notify the user, reconnect, resume.
Code: the account is marked as needing a new sign-in and clients show "Sign in again"; operations that fail with `AuthenticationFailed` dead-letter at once (decided in `seed-execution` E2), and nothing holds the account's other queued operations.
No test shows dead letters returning to the queue after the user signs in again.
Proposed: accept code, or raise a fix to hold an account's queue while it needs a new sign-in and release it on reconnect.
Decision (user, 2026-12-18): accept code; correct doc 10 to say an expired sign-in marks the account for a new sign-in and its failed operations dead-letter, with no pause or automatic resume. No follow-up.

**S5 - Locked files dead-letter at once (low).**
Doc 10: a locked file is retried later.
Code: a local file that cannot be opened, moved or deleted fails as `Permanent`, so it dead-letters at once; test `PhysicalLocalFileStoreShould.report_a_locked_file_as_a_permanent_failure` asserts this.
Linux file locks are advisory, so a locked file is rare on the target platform.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**S6 - A missing local path is not reconciled (low).**
Doc 10: a missing path means reconcile current state; never assume corruption.
Code: opening a file that has gone fails as `Permanent` (dead letter); deleting or moving an item that is already gone counts as done.
The next local scan sees the file gone and plans again, so the state is reconciled, but via a dead letter.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**S7 - No quarantine for corruption (low).**
Doc 10: corruption errors (invalid database state, broken snapshot chain, identity mismatch) are quarantined, logged and sent to a recovery workflow.
Code: only database corruption is detected, by the startup integrity check, and it puts the whole daemon into recovery mode; there is no per-item quarantine and no recovery workflow beyond leaving the file for diagnosis.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**S8 - Doc 21 resolution options not built (info).**
Doc 21 lists rename both, create copies and manual review; it already defers to doc 08's set.
Proposed: accept code (keep local, keep remote, keep both, defer, bulk).
Decision (user, 2026-12-18): accept code; no follow-up.

**S9 - Metric set differs from doc 12 (info).**
Doc 12 lists delta, upload and download request counts, provider failures, rate-limit events and average operation time.
Code: one `cloudsync.provider.requests` counter, operation duration histograms, and IPC and persistence metrics the doc does not mention; `TelemetryContractShould.emit_every_documented_metric` checks the built set.
Proposed: accept code; the spec names metric families, not instrument names.
Decision (user, 2026-12-18): accept code; no follow-up.

**S10 - "No try/catch in application code" is not true (low).**
Doc 10: there are no `try`/`catch` blocks in application code.
Code: nine production files have `catch` blocks, among them `LocalContentHash`, `OperationScheduler` and `GioFileTrash`; no architecture test enforces the rule.
Not specified (convention, not behaviour).
Proposed: accept and drop the claim from the doc, or raise a cleanup with an architecture test.
Decision (user, 2026-12-18): accept code; drop the "no try/catch" claim from doc 10. No follow-up.

**S11 - Behaviour in code that no doc describes (info).**
Specified from code: a waiting conflict is not raised twice; resolving an item with work in flight is refused; resolving a conflict whose item state is gone closes it without work;
  the keep-both copy name gets a numeric suffix when taken; partial bulk outcomes are reported; the local telemetry store with 7-day default retention and hourly pruning;
  provider and database health checks; requests refused in recovery mode.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**S12 - Progress throttling is by time, not count (info).**
Doc 12 prefers every 500 items or a time interval.
Code: crawl progress is throttled by time interval only.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.


## Test Evidence

Prefixes: `I:` `AStarDev.CloudSync.TestsIntegration`, `SE:` `SyncEngine.TestsUnit`, `D:` `Daemon.TestsUnit`, `DI:` `Daemon.TestsIntegration`, `P:` `Persistence.TestsUnit`, `Pr:` `Presentation.TestsUnit`, `E:` `Errors.TestsUnit`, `O:` `Observability.TestsUnit`, `OD:` `OneDrive.TestsUnit`,
`IPC:` `IPC.TestsUnit`, `A:` `AStarDev.CloudSync.TestsArchitecture`.
All mapped classes passed on 2026-12-18: 261 tests across these 11 projects.
**GAP** marks a scenario no test proves.

### cloudsync/conflict-resolution

| Scenario | Test |
| - | - |
| New conflict | I: `ConflictResolutionShould.journal_every_decision` |
| Conflict already waiting | I: `ConflictResolutionShould.mark_a_deferred_conflict_as_deferred_keep_it_listed_and_not_raise_it_again` |
| Announced with both sides | DI: `ConflictQueryShould.publish_conflict_detected_with_the_path_and_sides`, `publish_conflict_detected_and_conflict_resolved_to_a_subscriber` |
| Deleted side | DI: `ConflictQueryShould.describe_a_deleted_side_as_absent` |
| Paged listing | DI: `ConflictQueryShould.list_one_page_of_the_conflicts_oldest_first_with_how_many_the_job_has`, `list_nothing_for_an_unknown_job`; **GAP (partial)**: no test brings a page size outside 1 to 500 into range |
| Deferred conflict listed | DI: `ConflictQueryShould.list_a_deferred_conflict_with_its_status`; Pr: `ConflictsViewModelShould.keep_a_deferred_conflict_listed_marked_as_deferred` |
| Keep local, both sides changed | I: `ConflictResolutionShould.keep_local_by_uploading_the_local_file` |
| Keep remote, both sides changed | I: `ConflictResolutionShould.keep_remote_by_downloading_the_remote_file` |
| Both versions kept | I: `ConflictResolutionShould.keep_both_preserves_both_versions`; SE: `KeepBothShould.name_the_copy_with_date_and_time`, `convert_the_time_to_utc`, `keep_the_folder_and_handle_a_name_without_an_extension` |
| Copy name taken | SE: `KeepBothShould.add_a_numeric_suffix_when_the_name_exists` |
| Keep both copy cannot be written | **GAP**: no test shows the conflict left unresolved with nothing queued |
| Defer | I: `ConflictResolutionShould.defer_without_changing_the_item_or_queueing_work`; SE: `ConflictResolverShould.keep_a_deferred_conflict_listed_with_status_deferred` |
| Resolve later | I: `ConflictResolutionShould.resolve_a_deferred_conflict`; Pr: `ConflictsViewModelShould.resolve_a_deferred_conflict` |
| Resolution recorded | SE: `ConflictResolverShould.remove_a_resolved_conflict_and_still_journal_the_resolution`, `record_a_resolution_in_the_journal`; I: `ConflictResolutionShould.journal_a_decision_for_each_choice_and_announce_only_resolutions` |
| Resolved conflict removed from the store | P: `ConflictStoreShould.remove_a_conflict_so_it_is_no_longer_found_or_listed` |
| Unknown conflict | I: `ConflictResolutionShould.refuse_an_unknown_conflict`; D: `ResolveConflictShould.reject_a_conflict_that_does_not_exist` |
| Item state forgotten | I: `ConflictResolutionShould.resolve_conflicts_whose_item_state_was_forgotten` |
| Item with work in flight refused | **GAP**: `ResolutionErrorShould` checks only the error's code; no test resolves a busy item |
| Bulk choice | I: `ConflictResolutionShould.resolve_many_conflicts_with_one_choice_and_report_each`; Pr: `ConflictsViewModelShould.resolve_every_ticked_conflict_with_one_choice_in_a_bulk_action` |
| No ids | D: `ResolveConflictShould.reject_a_request_without_conflicts_as_a_validation_error` |
| Partial failure | I: `ConflictResolutionShould.resolve_many_conflicts_with_one_choice_and_report_each`; Pr: `ConflictsViewModelShould.show_the_reason_when_the_daemon_rejects_and_still_show_what_was_resolved` |
| Confirmation required | Pr: `ConflictsViewModelShould.ask_for_confirmation_and_send_nothing_until_confirmed` |
| Safest choice promoted | Pr: `ConflictsViewModelShould.offer_the_four_actions_and_promote_keep_both` |

### cloudsync/error-recovery

| Scenario | Test |
| - | - |
| Well-formed code | E: `ErrorCodeShould.accept_a_well_formed_code` |
| Malformed code | E: `ErrorCodeShould.return_a_failure_for_a_malformed_code` |
| Duplicate code | A: `ErrorsArchitectureTestsShouldEnsure.use_each_code_once`, `give_every_error_case_a_code_and_link`; E: `ErrorLinksShould.build_the_link_under_the_documented_root` |
| Healthy database | I: `IntegrityCheckShould.stay_in_normal_mode_on_a_healthy_database`; P: `DatabaseInitialiserShould.switch_on_write_ahead_logging` |
| Corrupt database | I: `IntegrityCheckShould.enter_recovery_mode_on_a_corrupt_database`; P: `DatabaseInitialiserShould.log_a_corrupt_database_through_the_generated_messages` |
| Status in recovery mode | DI: `DaemonServiceCollectionExtensionsShould.keep_serving_status_in_recovery_mode_and_report_the_database_unhealthy`; P: `DatabaseHealthCheckShould.be_unhealthy_in_recovery_mode`; D: `InfrastructureInitialisationStageShould.not_seed_classification_in_recovery_mode` |
| Request in recovery mode | D: `TagFilesByPathHandlerShould.RefuseInRecoveryMode`, `ImageFilesQueryShould.RefuseInRecoveryMode` |
| Refused at startup | D: `StateRecoveryShould.require_reauthentication_when_the_silent_token_fails`, `leave_the_status_alone_when_the_provider_cannot_be_reached` |
| Refused during sync | OD: `ReauthenticationMarkerShould.mark_the_account_when_a_call_is_refused_with_authentication_failure` |
| Health reported | D: `ProviderHealthCheckShould.be_degraded_and_name_the_account_that_needs_to_sign_in_again`; DI: `AccountsQueryShould.list_an_account_whose_sign_in_was_refused_as_needing_reauthentication` |
| Path escapes the root | SE: `PhysicalLocalFileStoreShould.refuse_a_path_that_leaves_the_root`, `name_the_help_link_in_the_failure_for_a_path_that_escapes_the_root` |
| Locked file | SE: `PhysicalLocalFileStoreShould.report_a_locked_file_as_a_permanent_failure` |
| Broken download stream | SE: `PhysicalLocalFileStoreShould.report_a_transient_failure_without_leaving_a_temporary_file_when_the_source_stream_breaks`, `treat_a_repeated_move_and_delete_as_done` |

### cloudsync/observability

| Scenario | Test |
| - | - |
| Direct logger call | A: `LoggingArchitectureTestsShouldEnsure.have_no_direct_logger_calls_in_production_code` |
| Event ID outside its block | A: `LogEventIdsArchitectureTestsShouldEnsure.be_unique_across_the_solution`, `fall_within_the_block_of_their_module` |
| Account hashed | O: `CorrelationScopeShould.include_the_correlation_ids_in_log_state_with_the_account_id_hashed` |
| Missing identifier | O: `CorrelationScopeShould.leave_out_the_ids_that_are_not_available` |
| No endpoint | O: `TelemetryRegistrationShould.start_when_no_otlp_endpoint_is_configured`; I: `TelemetryContractShould.run_without_apphost` |
| Malformed endpoint | O: `TelemetryOptionsShould.reject_a_malformed_otlp_endpoint`, `reject_an_otlp_endpoint_that_is_not_http_or_https` |
| Telemetry reference in Domain | I: `TelemetryContractShould.keep_domain_free_of_telemetry` |
| Change followed end to end | I: `TracingShould.link_planning_queue_execution_and_commit_in_one_trace`, `ConflictResolutionShould.span_the_resolution_of_a_conflict_and_the_operations_it_queues_in_one_trace`; IPC: `IpcTelemetryShould.propagate_trace_context_across_the_envelope` |
| Failed operation | I: `TracingShould.mark_a_failed_operation_span_as_an_error` |
| Operation completes | SE: `QueueMetricsShould.record_queue_latency_and_completed_and_failed`, `count_retries`; I: `TelemetryContractShould.emit_every_documented_metric` |
| Delta processed | SE: `PerformanceMetricsShould.record_reconciliation_and_delta_duration` |
| Open conflicts after restart | SE: `SyncMetricsShould.report_stored_open_conflicts_after_a_restart`; D: `ConflictStoreCountShould.count_open_and_deferred_conflicts_but_not_resolved_ones` |
| Store failure (open conflicts) | SE: `SyncMetricsShould.keep_the_last_open_conflict_count_when_the_store_fails` |
| Entries of one conflict | I: `ConflictResolutionShould.journal_every_decision`, `keep_entries_oldest_first_per_aggregate`; P: `EventJournalStoreShould.page_the_matching_entries_newest_first` |
| Retention | P: `EventJournalStoreShould.prune_entries_older_than_the_retention` |
| Pruning | P: `TelemetryStoreShould.prune_with_the_saved_retention_through_the_pruning_service`, `give_the_space_of_pruned_entries_back_to_the_disk`; **GAP (partial)**: the 7-day default and hourly schedule are not asserted |
| Store failure (telemetry) | D: `TelemetrySpanListenerShould.drop_spans_without_blocking_when_the_store_fails`; P: `TelemetryStoreShould.drop_and_count_a_batch_it_cannot_store` |
| Fast crawl | SE: `CrawlProgressThrottleShould.emit_at_most_one_event_per_interval`, `admit_the_first_event_at_once` |

### Gaps

Follow-ups for the user to decide; none changes the specs:
- A resolution refused because the item has work in flight.
- A keep-both copy that cannot be written leaves the conflict unresolved with nothing queued.
- A conflict page size outside 1 to 500 is brought into range.
- The local telemetry store's 7-day default retention and hourly pruning schedule.

## Risks / Trade-offs

- [S3 and S4 are user-facing safety gaps] -> listed as medium so the review decides between accepting and raising fixes; the specs describe today's behaviour either way.
- [Some guarantees rest on a single test] -> scenarios without a test are listed as gaps by task 2.4.

## Migration Plan

Documentation only; archive after review, rollback is reverting the commit.
