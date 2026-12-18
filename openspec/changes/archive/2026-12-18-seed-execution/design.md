# Design

## Context

See proposal.md - Why.
Docs 05, 06, 07 and 09 were compared with `AStarDev.CloudSync.SyncEngine` (`Operations`, `Crawling`), the operation, scope and item stores in Persistence, `AStarDev.CloudSync.IPC` (`Transport`, `Protocol`), `AStarDev.CloudSync.Ports` (`ICloudProvider`, `ProviderError`, `IOperationStore`) and the
OneDrive provider.
Same rule as `seed-sync-core`: the specs describe the code as built, and each disagreement is listed under Conflicts for Review.

## Goals / Non-Goals

**Goals:**
- Every SHALL in the five new specs and the reconciliation delta is true of the code today.
- Every doc/code disagreement found is listed with evidence for a per-item decision.
- Docs 05, 06, 07 and 09 keep only rationale; doc 01 loses the content routed here.

**Non-Goals:**
- Fixing any conflict found.
- Specifying the IPC message catalogue message by message (see Decisions).
- The conflict workflow of doc 07 and the error-code scheme beyond IPC replies: they belong to `seed-safety`.
- The scope-discovery user flow of doc 06 (sign in, browse tree, choose folders): it belongs to `seed-ux` (doc 20).

## Decisions

### IPC spec covers mechanics, not the message catalogue
Doc 07 lists about 150 commands, queries and events, and the list changes with almost every feature.
Specifying each message would make every feature change a spec change for no behavioural gain; each message's behaviour belongs in the spec of the feature it serves (search, classification, conflicts).
`cloudsync/daemon-ipc` therefore specifies transport, message kinds, framing, failure replies, the startup gate and reconnection.
The catalogue stays in doc 07 as a reference that is not normative.
Alternative considered: one requirement per message, rejected as churn.

### Folder removal lives with remote deletes
Doc 05 describes the folder-removal post-step; doc 06 describes the records it consumes.
Both are one behaviour (what happens on disk after a remote folder delete), so it is specified once, in `cloudsync/crawl-and-delta`.

### Local-only rows after a remote delete stay in crawl-and-delta
`seed-sync-core` routed this doc 01 content here.
It only happens as part of applying a remote delete, so `cloudsync/sync-state` is not modified.

### Routing of doc 01 content
| Doc 01 content | Goes to |
| - | - |
| `SyncScopes` table: path, exclusion, most-specific coverage | `cloudsync/sync-scopes` |
| `RemovedFolders` table | `cloudsync/crawl-and-delta` (folder removal requirement) |
| `Items` note: a remote delete turns a file still on disk into a local-only row | `cloudsync/crawl-and-delta` (remote deletes requirement) |
| Table shapes themselves | Stay in doc 01 as storage design |

## Conflicts for Review

**E1 - `Failed` status is never set (low, cleanup).**
Doc 05 state machine: Running, then Failed, then Pending or DeadLetter.
Code: a failure goes straight back to Pending with a retry time, or to DeadLetter (`IOperationStore.FailAsync`); nothing writes `OperationStatus.Failed`, though status counts still read it.
Spec: four states.
Proposed follow-up: remove the unused `Failed` value, or accept.
Decision (user, 2026-12-18): remove the unused `Failed` status. Follow-up: #785.

**E2 - Only transient failures retry (low).**
Doc 05: an operation is dead-lettered after a configurable retry threshold.
Code: only `Transient` retries (base 5 s, doubling, 5 attempts); `Permanent`, `AuthenticationFailed` and `InvalidDeltaToken` dead-letter on the first failure; `RateLimited` waits without using an attempt.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**E3 - Crash recovery keeps attempts and has no eligibility check (low).**
Doc 05: mark failed, increment attempts, requeue if eligible.
Code: `RequeueRunningAsync` returns running operations to pending; the attempt was counted at claim, and the next failure decides retry or dead letter.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**E4 - One operation per step, no read/verify/commit operations (low).**
Doc 05: a decision may produce ReadFile, UploadFile, VerifyUpload and CommitSnapshot operations.
Code: one operation per action; the baseline commit is done by the engine after the item's last operation succeeds (already in `cloudsync/sync-state`).
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**E5 - `Maintenance` priority unused (low, cleanup).**
Doc 05: maintenance work such as snapshot pruning and database cleanup runs at the lowest priority.
Code: pruning is an hourly background service, not an operation; nothing uses `Maintenance`, and no "manual sync" operation exists at `UserInitiated` (only conflict resolutions).
Proposed follow-up: remove `Maintenance`, or accept.
Decision (user, 2026-12-18): remove the unused `Maintenance` priority. Follow-up: #786.

**E6 - Separate executors (info).**
Doc 05 names `IOneDriveExecutor` and `ILocalFileExecutor`; code has one `IOperationExecutor`.
Proposed: accept code; doc rationale drops the names.
Decision (user, 2026-12-18): accept code; no follow-up.

**E7 - Behaviour in code that no doc describes (info).**
Specified from code: rate limits pause the whole account; pausing, holding and releasing jobs; requeue and discard of dead letters; pruning completed operations after 30 days; scope paths match whole segments, case-sensitively; 1 MiB frame limit and malformed-frame handling.
Decision (user, 2026-12-18): accept code; no follow-up.

**E8 - Windows named pipe not built (low).**
Doc 07 prefers a named pipe on Windows.
Code has the Unix domain socket only; the target platform is Fedora KDE.
Proposed: accept; leave Windows to a future change.
Decision (user, 2026-12-18): accept code; no follow-up.

**E9 - Files at the drive root not selectable on their own (low).**
Doc 06 lists "individual files at the drive root" as selectable.
Code: scopes are folders (`ScopeCoverage`); only the drive root scope covers root files, and no test shows a file scope.
Proposed: accept code, or raise a feature change if root-file selection is wanted.
Decision (user, 2026-12-18): accept code (folders-only scopes); drop the root-file claim from doc 06. No follow-up.

**E10 - Provider contract has grown (info).**
Doc 09's `ICloudProvider` has seven methods without accounts.
Code: every call but connect names its account; adds reconnect, disconnect, list children, folder path lookup, create folder, drive info, and resume tokens for paged listing and deltas.
The error set has a fifth case, `InvalidDeltaToken` (HTTP 410).
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**E11 - Graph 409 is transient (info).**
Doc 09 is silent; code maps 409 (concurrent writes to one path) to transient, so it retries, then dead-letters without raising a sync conflict.
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**E12 - Remote content hash missing from provider models (known).**
Provider items carry no content hash; already raised as #783 from `seed-sync-core` C1.
No new follow-up.
Decision (user, 2026-12-18): already tracked as #783; no new follow-up.

**E13 - Doc intent left out (info).**
Files On-Demand (doc 06, post-MVP) and further providers (doc 09; Google Drive and Dropbox are open as #364) are not specified.
Decision (user, 2026-12-18): accept code; no follow-up.

## Test Evidence

Prefixes: `I:` `AStarDev.CloudSync.TestsIntegration`, `P:` `Persistence.TestsUnit`, `D:` `Daemon.TestsUnit`, `Dom:` `Domain.TestsUnit`, `IPC:` `IPC.TestsUnit`, `Pr:` `Presentation.TestsUnit`, `OD:` `OneDrive.TestsUnit`.
All mapped classes passed on 2026-12-18: 502 tests across these 8 projects.
**GAP** marks a scenario no test proves.

### cloudsync/operation-execution

| Scenario | Test |
| - | - |
| Queue survives restart | I: `OperationQueueShould.keep_operations_across_a_restart` |
| Success / Retryable failure | I: `OperationQueueShould.retry_a_failed_operation_when_its_next_attempt_is_due_and_dead_letter_it_otherwise` |
| Back-off then dead letter | I: `OperationQueueShould.retry_with_back_off_before_dead_lettering` |
| Permanent failure | I: `OperationQueueShould.dead_letter_one_file_and_keep_processing_the_rest`, `ExecutorsShould.dead_letter_an_access_denied_file_and_continue` |
| Rate limited | I: `OperationQueueShould.keep_retrying_without_using_up_attempts_when_rate_limited`, `hold_back_every_pending_operation_of_the_account_when_rate_limited` |
| One bad file | I: `OperationQueueShould.dead_letter_one_file_and_keep_processing_the_rest` |
| User requeues a dead letter | **GAP (partial)**: P: `OperationStoreShould.clear_the_finish_time_of_a_requeued_dead_letter` does not assert attempts reset to zero |
| Crash while running | I: `OperationQueueShould.requeue_running_operations_after_a_restart` (asserts `Attempts = 1`); D: `QueueRecoveryStageShould.requeue_running_operations`, `leave_dead_letters_alone` |
| Two operations for one item | I: `OperationQueueShould.never_run_two_operations_for_one_item_at_once` |
| Priority then age | I: `OperationQueueShould.claim_by_priority_then_age` |
| Account at its limit | I: `OperationQueueShould.never_run_more_operations_for_an_account_than_its_limit`, `claim_for_another_account_while_one_is_at_its_limit`, `apply_a_changed_limit_on_the_next_claim` |
| No extra budget | I: `OperationQueueShould.run_one_operation_for_each_account_when_there_is_no_extra_budget` |
| Account gains work while running | I: `OperationQueueShould.give_an_account_added_while_running_a_worker_without_a_restart` |
| Held job | I: `OperationQueueShould.skip_the_claimed_operations_of_a_held_job` |
| File changed after planning | I: `FolderDeleteShould.never_delete_a_file_changed_since_the_observer_last_saw_it_even_when_size_and_time_match` |
| Path through a link | I: `FolderDeleteShould.never_delete_through_a_folder_that_has_become_a_link` |
| Old completed operation | P: `OperationStoreShould.prune_only_completed_operations_created_before_the_cutoff`, `prune_completed_operations_with_the_saved_retention_through_the_pruning_service` |

### cloudsync/sync-scopes

| Scenario | Test |
| - | - |
| Job without scope | I: `ScopeBoundaryShould.queue_nothing_while_the_job_has_no_scope`; Dom: `ScopeCoverageShould.cover_nothing_without_a_scope` |
| Included folder | Dom: `ScopeCoverageShould.cover_only_the_scope_folder_and_what_is_below_it` |
| Whole path segments only | **GAP (unconfirmed)**: rule is in the `ScopeCoverage` doc comment; no test named for `Docs2` or case |
| Excluded child | Dom: `ScopeCoverageShould.leave_an_excluded_subtree_out_of_an_included_parent` |
| Include inside an exclusion | Dom: `ScopeCoverageShould.allow_a_more_specific_included_scope_inside_an_exclusion` |
| Local file outside scopes | I: `ScopeBoundaryShould.queue_no_upload_for_a_local_file_outside_every_scope` |
| Scope removed | I: `ScopeBoundaryShould.plan_no_delete_once_the_scope_is_removed` |
| Deselect a folder | P: `OperationStoreShould.discard_only_pending_operations_in_a_deselected_folder_subtree`; **GAP (partial)**: no test asserts the local files stay on disk |
| Restart | I: `SyncScopeStoreShould.keep_scopes_across_a_restart`, `ScopeBoundaryShould.keep_the_scope_path_across_a_restart` |
| Parent renamed | I: `FolderRenameShould.keep_an_excluded_folder_excluded_after_the_folder_above_it_is_renamed` |

### cloudsync/crawl-and-delta and the cloudsync/reconciliation delta

| Scenario | Test |
| - | - |
| Restart mid-crawl | I: `InitialCrawlShould.resume_from_the_checkpoint_without_reindexing`, `index_700000_items_with_bounded_memory` |
| Completed scope | I: `InitialCrawlShould.skip_a_scope_that_already_completed` |
| Progress while crawling | I: `InitialCrawlShould.report_progress_with_a_total` |
| (metadata only, no content download) | **GAP**: no test asserts the crawl downloads nothing |
| One scope fails | I: `InitialCrawlShould.continue_other_scopes_when_one_fails`, `retry_a_transient_failure_and_carry_on` |
| Crawl completes | I: `InitialCrawlShould.store_a_delta_token_when_enumeration_completes` |
| Delta applied | I: `DeltaProcessingShould.apply_created_modified_deleted_and_renamed_items` |
| Failure mid-delta | I: `DeltaProcessingShould.store_the_new_token_only_after_the_page_is_applied`, `apply_every_page_and_keep_the_token_of_the_last` |
| Token rejected | I: `DeltaProcessingShould.reindex_the_scope_when_the_token_is_invalid`, `leave_other_scopes_alone_during_a_reindex` |
| Nothing changed | D: `IdlePlanningShould.write_nothing_when_planning_again_finds_no_new_work` and the `plan_again_after_*` tests |
| Unchanged / changed file under a deleted folder | I: `FolderDeleteShould.delete_the_unchanged_local_files_of_a_folder_graph_reports_alone_without_a_rescan_and_upload_nothing_after_a_restart`, `raise_a_conflict_instead_of_deleting_a_local_file_changed_inside_a_folder_deleted_remotely` |
| Untracked file | I: `FolderDeleteShould.never_delete_an_untracked_file_inside_a_folder_deleted_remotely` |
| Folder emptied by the deletes | I: `FolderDeleteShould.remove_the_local_folders_of_a_remotely_deleted_folder_once_their_files_are_deleted`, `remove_the_local_folders_after_daemon_restarts_between_the_delete_and_the_cleanup` |
| Folder holds an untracked file | I: `FolderDeleteShould.keep_a_folder_holding_an_untracked_file_and_forget_it` |
| Conflict below the folder | I: `FolderDeleteShould.keep_the_folders_of_a_child_kept_by_a_conflict_until_the_conflict_is_resolved` |
| Link or outside scope | I: `FolderDeleteShould.never_remove_a_linked_folder_or_anything_it_leads_to`, `leave_folders_outside_every_scope` |
| Folder renamed | I: `FolderRenameShould.update_every_descendant_path_and_move_the_local_folder_once` |
| Target occupied | I: `FolderRenameShould.touch_nothing_and_run_no_operation_while_the_target_is_occupied` |
| Folder became a link | I: `FolderRenameShould.never_move_a_folder_that_has_become_a_link` |
| New local file after a Download bootstrap | I: `BootstrapShould.apply_the_mode_to_the_first_plan_only` |

### cloudsync/daemon-ipc

| Scenario | Test |
| - | - |
| Socket permissions | IPC: `restrict_the_socket_to_its_owner`, `create_a_missing_socket_directory_restricted_to_its_owner` |
| Unusable socket path | IPC: `fail_to_start_when_the_socket_path_is_unusable` |
| Rejected command | D: handler tests such as `refuse_an_invalid_file_with_a_message` |
| Subscriber receives events | IPC: `push_events_to_a_subscriber` |
| Query result (projections) | `AStarDev.CloudSync.TestsArchitecture` (IPC must not depend on Persistence or Daemon) |
| Oversize frame | IPC: `reject_a_frame_over_the_maximum_size`, `return_a_failure_for_an_oversize_frame` |
| Malformed frame | IPC: `report_a_peer_that_sends_a_malformed_frame_and_keep_serving` |
| Response too large | IPC: `answer_with_a_failure_when_the_response_is_too_large` |
| Unreadable code | IPC: `drop_a_code_that_is_not_readable` |
| Request during startup | D: `StatusChannelStageShould.start_the_server_answering_only_the_daemon_status`, `StartupProgressShould.publish_each_step_with_its_detail` |
| Daemon unavailable | Pr: `ConnectionViewModelShould.show_disconnected_when_the_daemon_is_unavailable` |
| Daemon returns | Pr: `ConnectionViewModelShould.reconnect_when_the_daemon_returns` |
| (disconnecting a UI does not stop sync) | **GAP** |

### cloudsync/cloud-provider

| Scenario | Test |
| - | - |
| Engine runs on a fake provider | I: `FakeCloudProviderShould` and every integration class above, which run on the fake provider |
| Two accounts | OD: `keep_a_separate_token_for_each_account`; I: `InitialCrawlShould.crawl_each_job_with_its_own_account` |
| Remote move | I: `DeltaProcessingShould.apply_created_modified_deleted_and_renamed_items` |
| Multi-page delta | OD: `continue_from_the_resume_token_and_hold_back_the_delta_token_until_the_last_page` |
| Provider keeps its own modified time | I: `ExecutorsShould.not_download_a_new_file_it_uploaded_when_the_next_delta_reports_the_modified_time_onedrive_gave_it` |
| Folder lookup | OD: `find_a_folder_path_with_one_request` |
| Throttled | OD: `map_429_to_a_rate_limited_error_with_retry_after` |
| Server error or dropped connection | OD: `map_503_to_a_transient_error`, `map_409_to_a_transient_error`, `map_a_dropped_connection_to_a_transient_error` |
| Sign-in needed | OD: `map_401_to_an_authentication_failed_error`, `mark_the_account_when_a_call_is_refused_with_authentication_failure` |
| Spent delta token | OD: `map_gone_to_an_invalid_token` |
| Anything else | OD: `map_403_to_a_permanent_error`, `map_anything_else_to_permanent` |
| Cancelled during a stalled upload | OD: `propagate_caller_cancellation_during_a_stalled_chunk_upload` |
| Stalled download | OD: `fail_a_stalled_download_stream_with_an_io_error_after_the_stall_timeout`; I: `ExecutorsShould.retry_a_onedrive_download_whose_stream_stalls_and_finish_it_on_the_next_attempt` |
| Invalid stall timeout | OD: `reject_a_stall_timeout_that_is_not_positive_or_is_longer_than_a_timer_can_wait` (options validation; daemon start not exercised) |

### Gaps (follow-up, not part of this change)

1. Requeueing a dead letter resets its attempts to zero.
2. Scope paths match whole segments, case-sensitively.
3. Deselecting a scope leaves its local files on disk.
4. The crawl downloads no content.
5. Disconnecting a UI does not stop synchronisation.

No scenario was contradicted by the code or a test.

## Risks / Trade-offs

- [IPC catalogue left unspecified drifts further from code] → each feature layer change specifies the messages its behaviour needs; the catalogue is labelled as a reference that is not normative.
- [A requirement written from reading code is wrong where no test covers it] → tasks map every scenario to a test and list the gaps.
- [Proposal impact named FakeProvider] → the "engine runs on a fake provider" scenario relies on it; it is verified in tasks.

## Migration Plan

Documentation only; archive after review, rollback is reverting the commit.
