# Design

## Context

See proposal.md - Why.
Doc 25 was compared with `AStarDev.CloudSync.Classification`, the classification and search parts of Domain, Persistence, IPC and Daemon, and `AStarDev.CloudSync.Presentation` (Classifications, Search).
Doc 26 was compared with `AStarDev.CloudSync.Web` and the shared Presentation module.
Same rule as the earlier layers: the specs describe the code as built, and each disagreement is listed under Conflicts for Review.

## Goals / Non-Goals

**Goals:**
- Every SHALL in the three new specs is true of the code today.
- Every doc/code disagreement found is listed with evidence for a per-item decision.
- Docs 25 and 26 keep only rationale, and `CLAUDE.md` names the specs as the source of truth for behaviour.

**Non-Goals:**
- Fixing any conflict found.
- Module boundaries, project references, logging event ids, batch sizes and the Presentation module layout: NetArchTest and the architecture docs (11, 15) cover them, so they stay in docs, not specs.
- Doc 26's spike findings and slice plan: they record how the web client was built, not what it does.
- Restating shared client behaviour for the web: the UX specs already hold for both clients; `web-client` adds only what differs.

## Decisions

### Search is its own capability
Search uses classification but is mainly about finding files and removing duplicate copies, which deletes data.
A separate `cloudsync/file-search` keeps that safety behaviour easy to find and review.

### The web client is specified by difference
`cloudsync/web-client` states what the browser changes: who can connect, one connection per tab, routes, and platform adapters.
A requirement says shared behaviour holds on the web, so the UX specs need no web copies.

### Implementation details stay out of specs
Storage layout, batch sizes, the 9000 event-id block and module rules are design constraints enforced by tests, not user-visible behaviour.
They stay in the trimmed docs as rationale and in the architecture tests.

## Conflicts for Review

**W1 - "Suggested" is a source, not a status (low).**
Doc 25: a term has a status of suggested, active or ignored.
Code: `TermStatus` is `Active` or `Ignored`; `TermSource.Suggested` marks a word found in file names awaiting review, and a match on it is low confidence (`SignalCandidates.ConfidenceOf`).
Proposed: accept code; the spec says so.
Decision (user, 2026-12-18): accept code; no follow-up.

**W2 - Search and duplicate removal have no doc (info, safety-relevant).**
No architecture doc describes the Search screen, duplicate groups or removing copies.
Code: removal trashes each chosen local copy and then deletes its remote copy, never removes the last copy, removes nothing when a copy changed since listing, audits each file and is refused in recovery mode
(`RemoveDuplicateCopiesHandlerShould`, `DuplicateRemovalShould`).
Proposed: accept code; `cloudsync/file-search` is specified from code and tests.
Decision (user, 2026-12-18): accept code; no follow-up.

**W3 - An ignored word can still be promoted (info).**
Doc 25: an ignored word is kept so it never comes back.
Code: it is never suggested again, but the user can still promote it explicitly (`ClassificationSuggestionsShould.promote_a_previously_ignored_word`).
Proposed: accept code.
Decision (user, 2026-12-18): accept code; no follow-up.

**W4 - Doc 26 describes work in progress (info).**
Doc 26 says only Dashboard and Activity view models live in Presentation "so far", lists refactors still needed and gives a slice plan with issue numbers.
Code: every page listed is built (`AStarDev.CloudSync.Web.TestsUnit/Components/*PageShould`) and the refactors are done.
Proposed: accept code; the trimmed doc keeps only the decisions and their reasons.
Decision (user, 2026-12-18): accept code; no follow-up.

**W5 - No first-run journey on the web (info).**
Doc 26 keeps onboarding in the Avalonia client "for now"; code agrees, and the web has no onboarding.
Proposed: accept code; the spec marks onboarding desktop-only.
Decision (user, 2026-12-18): accept code; no follow-up.

## Open Question

Docs 11 (module boundaries), 14 (startup and composition), 15 (architecture testing) and 16 (roadmap) are in no layer.
Proposed: keep 11 and 15 as architecture docs, since NetArchTest enforces them; mark 16 as history; leave 14 as a doc, since `cloudsync/error-recovery` and `cloudsync/daemon-ipc` already specify the startup behaviour users see.
Decision (user, 2026-12-18): accept the proposal; docs 11, 14, 15 and 16 stay docs, with 16 marked as history.

## Test Evidence

Prefixes name the test project under `apps/desktop/AStarDev.CloudSync/`: `Cl:` Classification.TestsUnit, `Pe:` Persistence.TestsUnit, `D:` Daemon.TestsUnit, `DI:` Daemon.TestsIntegration, `Pr:` Presentation.TestsUnit, `UI:` UI.TestsUnit, `W:` Web.TestsUnit, `WI:` Web.TestsIntegration.
All mapped classes passed on 2026-12-18: 392 tests (Cl 119, Pe 60, D 31, DI 39, Pr 67, UI 1, W 60, WI 15).
**GAP** marks a scenario no test proves.

### cloudsync/file-classification

| Scenario | Test |
| - | - |
| Item deleted | Pe: `FileClassificationStoreShould.remove_links_when_the_item_is_removed`; Cl: `ClassifyingItemIndexStoreShould.remove_the_links_of_a_deleted_item` |
| Same link twice | Pe: `FileClassificationStoreShould.assign_a_user_link_twice_without_a_duplicate` |
| Reclassified file with a user link | Pe: `FileClassificationStoreShould.keep_user_links_when_replacing_automatic_links`, `leave_a_user_link_a_user_link_when_classification_finds_the_same_term` |
| Newer seed after an ignore | Cl: `ClassificationSeederShould.keep_a_term_the_user_ignored_when_a_new_seed_version_arrives` |
| Same version again | Cl: `ClassificationSeederShould.apply_the_shipped_seed_once_per_version`; D: `InfrastructureInitialisationStageShould.not_apply_the_classification_seed_twice`, `not_seed_classification_in_recovery_mode` |
| Extension and folder | Cl: `FileClassifierShould.link_a_file_to_terms_from_extension_folder_and_words`, `FolderSegmentSignalShould.match_regardless_of_the_folder_casing`, `DictionaryTermSignalShould.match_the_words_of_a_camel_case_file_name` |
| Ignored term | Cl: `ClassificationCombinerShould.drop_the_candidate_of_an_ignored_term`, `ExtensionSignalShould.return_nothing_for_an_ignored_term` |
| Vocabulary cannot load | Cl: `ClassifyingItemIndexStoreShould.return_the_inner_result_when_the_vocabulary_cannot_be_loaded`, `classify_again_when_the_vocabulary_changes_while_a_page_is_classified` |
| Promote | Cl: `ClassificationSuggestionsShould.promote_a_word_to_an_active_user_term_that_stops_being_suggested` |
| Ignore | Cl: `ClassificationSuggestionsShould.not_suggest_an_ignored_word_again` |
| Existing term | D: `TagFilesByPathHandlerShould.LeaveAnExistingTermUnchanged`, `NotLinkAnIgnoredTerm` |
| Unknown and outside paths | D: `TagFilesByPathHandlerShould.ReportUnknownAndOutOfScopePaths` |
| Shared term (untag) | D: `TagFilesByPathHandlerShould.UntagOnlyTheNamedLinksAndKeepTheTerms`, `UntagTwiceSafelyAndAuditEachRemovedLinkOnce` |
| Cancelled run | Cl: `ClassificationReclassifierShould.stop_on_cancellation_and_give_the_same_links_on_rerun` |
| Second start | Cl: `ClassificationReclassifierShould.return_already_running_for_a_second_start`; D: `ReclassifyTrackerShould.refuse_a_second_run_while_one_is_active` |
| Newer seed (reclassify) | Cl: `ClassificationReclassifierShould.run_again_when_a_newer_seed_was_applied_since_the_last_run`; D: `ClassificationReclassifyServiceShould.start_after_the_startup_sequence` |
| Export | Pr: `ClassificationTransferShould.export_every_category_term_and_unreviewed_suggestion_with_counts`; D: `ClassificationTransferHandlerShould.send_an_export_larger_than_one_frame_in_parts_and_take_it_back` |
| Invalid file | Pr: `ClassificationTransferShould.change_nothing_when_the_file_is_invalid`, `show_the_daemons_reason_when_the_file_is_invalid` |
| Clash | Pr: `ClassificationTransferShould.take_the_imported_source_and_status_on_a_clash_and_delete_nothing`, `create_no_duplicates_when_the_same_file_is_imported_twice` |
| Order chosen twice | Pr: `ClassificationsViewModelShould.ask_the_daemon_for_the_order_and_reverse_it_when_the_column_is_chosen_again` |
| Refused change | Pr: `ClassificationEditingShould.show_the_daemons_reason_and_keep_the_text_when_a_change_is_refused`; DI: `ClassificationCommandsShould.refuse_a_blank_or_taken_category_name_and_a_category_that_holds_terms` |
| Run ends | Pr: `ClassificationEditingShould.start_a_reclassify_follow_its_progress_and_read_the_terms_again_when_it_ends`, `show_the_status_of_a_run_that_started_elsewhere` |

### cloudsync/file-search

| Scenario | Test |
| - | - |
| Two categories | Pe: `FileSearchStoreShould.match_any_chosen_term_of_a_category_and_every_category_through_active_terms_only`; Pr: `SearchViewModelShould.match_any_chosen_term_of_a_category_and_every_category` |
| Folder words | Pe: `FileSearchStoreShould.match_every_word_of_the_name_in_any_order_ignoring_accents_and_in_folders_only_when_asked` |
| Paging | Pr: `SearchViewModelShould.page_through_the_results_of_the_search_that_was_run`; D: `FileSearchQueriesShould.answer_at_most_a_hundred_files_that_fit_one_ipc_message_and_accept_out_of_range_paging` |
| Opened again | Pr: `SearchViewModelShould.keep_the_last_results_when_opened_again_without_searching`, `keep_the_chosen_terms_across_a_refresh_and_drop_a_term_that_is_gone` |
| Online-only file | W: `SearchThumbnailEndpointShould.identify_files_that_must_not_be_read`; Pr: `SearchViewModelShould.give_each_ui_a_path_only_for_supported_local_images` |
| Different accounts | Pe: `DuplicateStoreShould.NotGroupFilesInDifferentAccounts`, `ExcludeEmptyAndUnhashedFiles`, `OrderGroupsByWastedSpace` |
| Copy changed | D: `RemoveDuplicateCopiesHandlerShould.RemoveNothingWhenAKeptCopyChanged`, `RemoveNothingWhenAChosenCopyChanged`, `RefuseRemovingEveryCopy` |
| Removed | DI: `DuplicateRemovalShould.PlanDeleteRemoteAfterTrash`; D: `RemoveDuplicateCopiesHandlerShould.RecordAnAuditEntryPerFile`; Pr: `SearchViewModelDuplicatesShould.send_the_chosen_copies_and_show_what_happened` |

### cloudsync/web-client

| Scenario | Test |
| - | - |
| Another machine | **GAP**: `Program.cs` listens on `IPAddress.Loopback`; no test checks it |
| Two tabs | W: `WebServiceCollectionExtensionsShould.give_each_browser_tab_its_own_connection`, `ConnectionCircuitHandlerShould.connect_when_the_circuit_opens_and_stop_when_it_closes` |
| Early event | W: `CircuitDispatcherShould.hold_work_posted_before_the_layout_attaches_and_run_it_in_order_on_attach` |
| Unknown address | WI: `PageNotFoundShould.load_the_custom_404_page`; W: `ScreenRoutesShould.find_no_screen_for_another_path` |
| Deep link | W: `ScreenRoutesShould.carry_the_target_as_an_escaped_query_value`, `WebNavigationServiceShould.change_the_address_and_tell_the_screen_its_target` |
| Disconnected | W: `StatusBarShould.show_the_shared_status_bar_texts_with_an_unknown_health_while_disconnected` |
| Import too large | W: `BrowserFilePickerShould.give_a_file_over_the_import_limit_its_size_without_uploading_it` |
| Hidden folders | W: `ServerFolderPickerShould.list_the_folders_of_the_start_folder_in_name_order_without_files_hidden_folders_or_links` |
| Unknown theme | W: `CssThemeServiceShould.refuse_an_unknown_theme_and_keep_the_current_one` |
| Unsupported file | W: `SearchThumbnailEndpointShould.not_serve_an_unsupported_or_missing_file` |

### Gaps

Follow-ups for the user to decide; none changes the specs:
- No test checks that the web client listens on the loopback address only.
- No test checks that help links open in a new tab (`wwwroot/app.js`).

## Risks / Trade-offs

- [Duplicate removal deletes data on both sides] -> its guarantees are specified in full and listed as W2 so the user reviews them explicitly.
- [Specifying the web by difference can hide a gap] -> the web page tests are mapped to the shared requirement in task 2.3.

## Migration Plan

Documentation only; archive after review, rollback is reverting the commit.
