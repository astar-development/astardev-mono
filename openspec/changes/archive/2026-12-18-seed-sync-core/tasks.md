# Tasks

## 1. Review conflicts

- [x] 1.1 Walk the user through design.md Conflicts for Review C1-C7 and record each decision (accept code, or raise a follow-up change) in design.md; verify every entry has a recorded decision
- [x] 1.2 For each conflict the user wants fixed (C1 and C5 proposed), raise a GitHub issue or OpenSpec change named in design.md; verify the issue or change exists and is linked from its conflict entry

## 2. Verify specs against tests

- [x] 2.1 Map every `cloudsync/sync-state` scenario to a test in `AStarDev.CloudSync.SyncEngine.TestsUnit` (Planning or Operations); record the mapping in design.md and verify each named test exists with `dotnet test --project apps/desktop/AStarDev.CloudSync/AStarDev.CloudSync.SyncEngine.TestsUnit
  --filter-method "<name>"`
- [x] 2.2 Map every `cloudsync/reconciliation` scenario to a test in `ReconcilerShould` or `OperationPlannerShould`; record the mapping and verify the same way
- [x] 2.3 Map every `cloudsync/rename-detection` scenario to a test in `RenameDetectionShould` or `CanonicalStateBuilderShould`; record the mapping and verify the same way
- [x] 2.4 List scenarios with no test in design.md as follow-up items, and correct any scenario the code or a test contradicts; verify `openspec validate seed-sync-core --strict` passes

## 3. Trim docs to rationale

- [x] 3.1 Trim `docs/architecture/01 cloudsync-sync-state-model.md`: remove behaviour now in `cloudsync/sync-state`, keep rationale and the content design.md routes to later layers, add a pointer to the spec; verify no SHALL-level statement in the doc duplicates the spec
- [x] 3.2 Trim `02 cloudsync-reconciliation-algorithm.md` and `03 cloudsync-reconciliation-decision-table.md` to rationale (why Known State is mandatory, why ambiguity is a conflict), pointing at `cloudsync/reconciliation`; verify the decision tables are gone from the docs
- [x] 3.3 Trim `04 cloudsync-rename-detection-rules.md` to rationale (why a false negative beats a false positive, why identity needs equal size), pointing at `cloudsync/rename-detection`; verify confidence-threshold wording is removed
- [x] 3.4 Update `docs/architecture/00 architecture-index.md` entries 1-4 to say behaviour lives in `openspec/specs/cloudsync/`; verify the links resolve
- [x] 3.5 Verify every trimmed doc keeps lines under 300 characters with `dotnet test --project tests/AStarDev.Repository.TestsArchitecture`

## Workflow follow-up

- Archive the change once the user approves the conflict decisions and trimmed docs.
- Run `openspec list --specs` after archive and verify the three `cloudsync/` specs are listed.
- Start `seed-execution` (docs 05-07, 09), which also takes the routed scope content from doc 01.
