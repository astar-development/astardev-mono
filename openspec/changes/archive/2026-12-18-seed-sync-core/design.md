# Design

## Context

See proposal.md - Why.
Docs 01-04 were compared with the SyncEngine planning code (`Reconciler`, `RenameDetector`, `CanonicalStateBuilder`, `BootstrapResolver`, `OperationPlanner`, `KnownSnapshotCommitter`) and the persistence that feeds it.
The specs in this change describe the code as built.
Where code and doc disagree, the spec follows the code and the disagreement is listed under Conflicts for Review below.

## Goals / Non-Goals

**Goals:**
- Every SHALL in the three specs is true of the code today.
- Every doc/code disagreement found is listed with evidence, so the user decides per item whether the code or the doc intent should change.
- Docs 01-04 keep only rationale once the specs exist.

**Non-Goals:**
- Fixing any conflict found: fixes become their own changes.
- Specifying doc 01 content that belongs to a later layer (see Decisions - Routing).

## Decisions

### Specs follow the code, conflicts are listed, not resolved
Chosen with the user in explore.
The alternative, seeding from the docs and marking unbuilt parts, would leave specs claiming behaviour the system lacks.

### Capabilities live under `cloudsync/`
The repository is a monorepo; PhotoManager and Wallhaven specs can sit beside `cloudsync/` later without renaming.

### Specs name behaviour, not types
Specs speak of baseline, observations, provider item id and fingerprint, never of `CanonicalItemState` or `SyncDecisionType`.
The type names stay in this design and in the docs' rationale, so a refactor does not touch a spec.

### Routing of doc 01 content that is not sync-core behaviour

| Doc 01 content | Goes to |
| - | - |
| SQLite schema tables, record shapes, strong-typing and immutability guidance | Stays in doc 01 as rationale; not behaviour |
| "Only the Sync Engine mutates state" | Stays in doc 01 rationale; it is a module boundary (doc 11), not observable behaviour |
| Conflict lifecycle (resolved conflicts deleted, deferred stay) | `seed-safety` (conflict-resolution) |
| Event journal | `seed-safety` (observability) |
| Sync scopes, most-specific scope coverage, `RemovedFolders`, remote delete turning a row local-only | `seed-execution` (crawl-and-delta-sync, doc 06) |

### Test evidence per scenario
Each scenario is mapped to an existing test in `AStarDev.CloudSync.SyncEngine.TestsUnit/Planning` (`ReconcilerShould`, `RenameDetectionShould`, `CanonicalStateBuilderShould`, `OperationPlannerShould`) or to `Operations` tests for baseline commits.
A scenario with no test is listed in tasks; whether to add the test is a follow-up change, not part of this one.

## Conflicts for Review

Each entry: what the doc says, what the code does, evidence, proposed follow-up.

**C1 - Remote content fingerprints are never recorded (high).**
Doc 03 "Create + Create, same identity: NoOp".
Code decides "same creation" only when paths match and both sides have equal fingerprints (`Reconciler.IsSameCreation`, `BootstrapResolver.IsSame`).
Remote snapshots are written with no hash (`ItemIndexStore` observes remote snapshots with `Option.None<string>()` for the hash), and the OneDrive provider never reads `quickXorHash`.
Effect: in Merge bootstrap every file present on both sides without baseline becomes a create-create conflict; in Download or Upload bootstrap every such file is copied again.
The spec states the rule as coded.
Follow-up: a change to record the provider's content hash (OneDrive `quickXorHash`, same algorithm as the local `QuickXorHash`), or confirm the behaviour is intended.
Decision (user, 2026-12-18): raise a fix. Follow-up: #783.

**C2 - Identity rename also needs equal size (low).**
Doc 04: identity unchanged and path changed is a rename.
Code also requires equal size, to reject a reused inode holding other content.
Follow-up: none; the spec keeps the stricter rule, doc 04 rationale records why.
Decision (user, 2026-12-18): accept code; no follow-up.

**C3 - No confidence threshold; content match is binary (low).**
Doc 04 describes confidence levels, a threshold and fingerprint match as "likely rename".
Code has no score: a content match is a rename when fingerprint, size and modified time match, at least one identity is missing, and the pairing is unique.
The uniqueness rule is not in the doc at all.
Follow-up: none; doc rationale is rewritten to match.
Decision (user, 2026-12-18): accept code; no follow-up.

**C4 - Temporal correlation not built (low).**
Doc 04 lists timing as a third, weakest signal that is "never sufficient alone".
Code does not use timing.
The spec keeps only the guarantee: timing alone never proves a rename.
Follow-up: none, unless you want timing as a tie-breaker; that would be a new change.
Decision (user, 2026-12-18): accept code; no follow-up.

**C5 - Remote rename detector unused (low, cleanup).**
Doc 04 bases remote renames on provider item id; the behaviour holds because rows are keyed by provider id, so a remote move updates the row's path.
`RenameDetector.DetectRemote` exists and is tested but has no production caller.
Follow-up: a cleanup change to delete it, or keep it with a reason.
Decision (user, 2026-12-18): delete `DetectRemote` and its tests. Follow-up: #784.

**C6 - Behaviour in code that no doc describes (info).**
Specified from code: unobserved local side is not a deletion; local-only rows join the remote item at their path; change detection uses fingerprint or ETag, else size and modified time with a 1 ms tolerance; Download and Upload bootstrap modes; a baseline is committed only after success and a
failed commit retries the operation.
Follow-up: none; the specs now own these.
Decision (user, 2026-12-18): accept code; no follow-up.

**C7 - Merge is narrower than Master Rule 3 (info).**
Doc 03 Rule 3: "both sides changed different concerns: Merge".
Code merges only a pure rename on one side against a pure content change on the other; a side that renamed and modified against a side that modified is a modify-modify conflict, which is doc Rule 4.
Follow-up: none; the doc's rules overlap and the code picks the safer one.
Decision (user, 2026-12-18): accept code; no follow-up.

## Test Evidence

Prefix `U:` is `AStarDev.CloudSync.SyncEngine.TestsUnit/Planning`, `I:` is `AStarDev.CloudSync.TestsIntegration`.
All mapped classes passed on 2026-12-18 (unit: `ReconcilerShould`, `RenameDetectionShould`, `CanonicalStateBuilderShould`, `OperationPlannerShould`, 100 tests; integration: `BootstrapShould`, `PlannerShould`, `ExecutorsShould`, 39 tests).
**GAP** marks a scenario with no test that proves it.

### cloudsync/sync-state

| Scenario | Test |
| - | - |
| Remote move keeps the item | U: `CanonicalStateBuilderShould.use_the_local_file_at_the_baseline_path_when_the_remote_renamed_the_item` |
| Proven local move keeps the item | U: `CanonicalStateBuilderShould.treat_a_missing_local_file_with_a_proven_new_path_as_a_rename` |
| Never-reconciled item has no baseline | U: `ReconcilerShould.treat_creations_with_equal_fingerprints_as_the_same_item` and the other `treat_creations_*` tests |
| Changes measured against baseline | U: `ReconcilerShould.apply_the_decision_table` (row None, Modified) |
| Failed operation keeps old baseline | **GAP (partial)**: I: `PlannerShould.commit_the_known_snapshot_only_after_success` proves a failure commits nothing, but for an item with no prior baseline |
| Successful operation records new baseline | I: `PlannerShould.commit_the_known_snapshot_only_after_success`; U: `OperationPlannerShould.plan_a_download_that_baselines_the_remote_state` |
| Stored work whose commit fails runs again | **GAP** |
| Known item not yet scanned locally | U: `ReconcilerShould.leave_a_known_item_alone_when_the_disk_was_never_observed_for_it` |
| New local file at a remote item's path | U: `CanonicalStateBuilderShould.join_a_local_only_row_to_the_remote_row_at_the_same_path` |
| Local file with no remote counterpart | U: `CanonicalStateBuilderShould.list_remote_rows_then_orphaned_baselines_then_new_local_files` |

### cloudsync/reconciliation

| Scenario | Test |
| - | - |
| Same state, same decision | **GAP** (the reconciler is pure, but no test asserts it) |
| Fingerprints decide when both present | U: `ReconcilerShould.ignore_a_touch_that_leaves_the_fingerprint_unchanged` |
| Size and time decide without fingerprints | U: `ReconcilerShould.treat_a_local_file_whose_time_differs_only_below_storage_precision_as_unchanged` |
| ETag decides when recorded | **GAP** (decision-table rows change size and ETag together) |
| No changes | U: `ReconcilerShould.apply_the_decision_table` (None, None) |
| Local content change / Remote rename / Local delete / Remote delete | U: `ReconcilerShould.apply_the_decision_table` (single-side rows) |
| Local rename and modify together | U: `ReconcilerShould.apply_the_decision_table` (Renamed\|Modified, None); U: `OperationPlannerShould.order_a_rename_before_the_content_update_by_priority` |
| Local create / Remote create | U: `ReconcilerShould.apply_the_decision_table` (Created rows) |
| Same creation on both sides | U: `ReconcilerShould.treat_creations_with_equal_fingerprints_as_the_same_item` |
| Creation not provably the same | U: `ReconcilerShould.treat_creations_with_equal_path_size_and_time_but_no_proof_as_a_conflict`, `treat_creations_with_different_fingerprints_as_a_conflict` |
| Symmetric delete | U: `ReconcilerShould.apply_the_decision_table` (Deleted, Deleted) |
| Modify against delete / Rename against delete | U: `ReconcilerShould.apply_the_decision_table` (KeepDelete rows) |
| Concurrent modification | U: `ReconcilerShould.produce_a_conflict_for_modify_modify` |
| Same rename on both sides / Different renames | U: `ReconcilerShould.apply_the_decision_table` (Renamed, Renamed rows) |
| Local rename, remote modify | U: `OperationPlannerShould.recover_a_local_rename_and_a_remote_update_from_a_merge` |
| Remote rename, local modify | U: `OperationPlannerShould.recover_a_remote_rename_and_a_local_update_from_a_merge` |
| Conflict plans no operations | I: `BootstrapShould.merge_mode_creates_a_conflict_when_both_sides_differ` (plan summary 1 operation, 1 conflict; the operation belongs to another file) |
| Download mode, file only remote / file on both sides differs / file only local | I: `BootstrapShould.download_mode_makes_remote_authoritative` |
| Upload mode, file only local | I: `BootstrapShould.upload_mode_makes_local_authoritative` |
| Merge mode uses reconciliation | I: `BootstrapShould.merge_mode_creates_a_conflict_when_both_sides_differ` |

### cloudsync/rename-detection

| Scenario | Test |
| - | - |
| Name change | **GAP** (tests move between folders only; detection ignores which path segment changed) |
| Folder change | U: `RenameDetectionShould.apply_the_doc_04_rules` |
| Provider id unchanged, path changed | U: `ReconcilerShould.apply_the_decision_table` (None, Renamed); U: `CanonicalStateBuilderShould.use_the_local_file_at_the_baseline_path_when_the_remote_renamed_the_item` |
| Same identity and size | U: `RenameDetectionShould.prefer_identity_over_fingerprint`, `apply_the_doc_04_rules` |
| Reused identity with other content | U: `RenameDetectionShould.not_trust_a_reused_identity_with_a_different_size` |
| No identity, matching content | U: `RenameDetectionShould.apply_the_doc_04_rules`, `match_a_fingerprint_whose_time_differs_only_below_storage_precision` |
| Different identities, matching content | U: `RenameDetectionShould.not_trust_an_identity_from_another_device` |
| No fingerprint | U: `RenameDetectionShould.prefer_a_missed_rename_to_a_false_rename` (second assertion) |
| Two candidates for one missing file | U: `RenameDetectionShould.prefer_a_missed_rename_to_a_false_rename`, `leave_two_identical_creates_unpaired` |
| One new file matches two missing files | U: `RenameDetectionShould.leave_two_deletes_matching_one_create_unpaired` |
| Delete then create of unrelated content | U: `RenameDetectionShould.prefer_a_missed_rename_to_a_false_rename` (third assertion) |

### Gaps (follow-up, not part of this change)

1. Failed operation keeps an existing baseline (item already reconciled once).
2. A failed baseline commit retries the operation.
3. Reconciling the same state twice gives equal decisions.
4. A differing ETag alone, with equal size and time, marks the remote side modified.
5. A name-only rename in the same folder.

No scenario was contradicted by the code or a test.

## Risks / Trade-offs

- [A requirement written from reading code is wrong in a case no test covers] → tasks map every scenario to a test and list the gaps.
- [Docs trimmed before a later layer has specs for routed content] → routed doc 01 content stays in doc 01 until its layer change seeds it; only sync-core behaviour is removed now.
- [C1 is a real defect hidden as a spec] → it is first in the review list, and the spec wording makes the fingerprint requirement explicit so a fix changes the spec visibly.

## Migration Plan

Documentation only.
Archive the change after review; rollback is reverting the commit.
`CLAUDE.md` keeps pointing at `docs/architecture/` until `seed-classify-web`.
