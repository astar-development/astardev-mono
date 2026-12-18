# Proposal

## Why

CloudSync behaviour is described only in the numbered architecture docs under `docs/architecture/`, which were written before the code and have since drifted from it in both directions.
OpenSpec specs become the source of truth for behaviour, and this change seeds the first layer, the sync core (docs 01-04), to prove the format before the other four layer changes follow.

## What Changes

- Seed specs for the sync core from `01 cloudsync-sync-state-model.md`, `02 cloudsync-reconciliation-algorithm.md`, `03 cloudsync-reconciliation-decision-table.md` and `04 cloudsync-rename-detection-rules.md`.
- Each requirement describes behaviour as built and tested, verified against the code; where a doc and the code disagree, the code wins.
- Every doc/code conflict is listed in `design.md` for review, with the doc's claim, the code's actual behaviour and the evidence.
- Doc intent that was never built is left out of the specs and recorded either as a candidate future change or as a rationale note in the doc.
- Trim docs 01-04 to rationale (the "why"), removing normative behaviour statements that now live in the specs, and point each doc at its spec.
- No application code changes: this change documents behaviour, it does not alter it.

## Capabilities

### New Capabilities

- `cloudsync/sync-state`: the canonical state model: Known State as authoritative, Local and Remote as observations, and identity kept separate from path.
- `cloudsync/reconciliation`: deterministic reconciliation of Local and Remote change sets against Known State into sync decisions, including the decision table outcomes and when competing intent becomes a conflict.
- `cloudsync/rename-detection`: identity-based rename detection, the evidence that qualifies a rename, and preferring a missed rename over a false one.

### Modified Capabilities

None: no specs exist yet.

## Impact

- New files under `openspec/specs/cloudsync/` once the change is archived.
- `docs/architecture/` docs 01-04 are trimmed to rationale; `00 architecture-index.md` is updated to point at the specs for behaviour.
- Code read for verification, not changed: `AStarDev.CloudSync.Domain` (snapshots, identities, `KnownSnapshot`, `CanonicalItemState`), `AStarDev.CloudSync.SyncEngine/Planning` (`ChangeSet`, `SyncDecisionType`, `DetectedRename`, `RenameEvidence`), and their tests in
  `AStarDev.CloudSync.Domain.TestsUnit` and `AStarDev.CloudSync.SyncEngine.TestsUnit`.
- `CLAUDE.md` still calls the docs the spec until the last layer change (`seed-classify-web`) repoints it.
