# Proposal

## Why

`seed-sync-core` and `seed-execution` moved the sync core and execution layer from `docs/architecture/` into OpenSpec specs, with the code winning over the docs.
This change seeds the safety layer: conflict resolution, error handling and recovery, and observability (docs 08, 10, 12 and 21).
It also takes the content earlier changes routed here: the conflict lifecycle and event journal from doc 01, and the conflict workflow left in doc 07.

## What Changes

- Seed specs from `08 conflict-resolution-ux.md`, `10 error-handling-and-recovery-strategy.md`, `12-observability-and-telemetry-strategy.md` and `21 conflict-resolution-screens-ux.md`.
- Seed the "Conflict Workflow" section of `07 daemon-and-ui-ipc-contract.md` and the conflict lifecycle and event journal content routed from `01 cloudsync-sync-state-model.md`.
- Each requirement describes behaviour as built and tested; where a doc and the code disagree, the code wins.
- Every doc/code conflict is listed in `design.md` for review, with the doc's claim, the code's behaviour and the evidence.
- Doc intent never built is left out of the specs.
- Behaviour already specified is not repeated: retries, back-off and the dead-letter queue stay in `cloudsync/operation-execution`; provider error translation and cancellation stay in `cloudsync/cloud-provider`; IPC error replies stay in `cloudsync/daemon-ipc`.
- Screen layout, wording and look in doc 21 belong to `seed-ux`; this change keeps only the behaviour the screens must guarantee.
- Trim docs 08, 10, 12 and 21 to rationale and point each at its spec; remove the conflict workflow from doc 07.
- No application code changes.

## Capabilities

### New Capabilities

- `cloudsync/conflict-resolution`: how a detected conflict is stored, listed and resolved: conflict categories, keep local, keep remote, keep both and defer, bulk resolution, the conflict queries, commands and events, and the rule that no resolution loses user data without a recoverable copy.
- `cloudsync/error-recovery`: what happens when things go wrong outside the operation queue: error classification and the single error-code and help-link scheme, daemon startup and database recovery, expired authentication, and locked, denied or missing local paths.
- `cloudsync/observability`: what the daemon makes observable: structured source-generated logging with stable event IDs, correlation identifiers, metrics, traces, the event journal, throttled progress reporting, and observability wiring that stays optional at runtime.

### Modified Capabilities

None expected.
If checking the code shows a gap in an existing spec (for example, how a resolved conflict re-enters reconciliation), the change adds requirements there without changing existing ones, and `design.md` names it.

## Impact

- New specs under `openspec/specs/cloudsync/` when the change is archived.
- `docs/architecture/` docs 08, 10, 12 and 21 are trimmed to rationale; doc 07 loses its conflict workflow; `00 architecture-index.md` entries 8, 10, 12 and 21 point at the specs.
- Code read to check behaviour, not changed: `AStarDev.CloudSync.SyncEngine` (`ConflictResolution`, `Telemetry`), `AStarDev.CloudSync.Errors`, `AStarDev.CloudSync.Observability`, `AStarDev.CloudSync.Persistence` (conflict and journal stores,
  database recovery), `AStarDev.CloudSync.Daemon`, `AStarDev.CloudSync.IPC` and `AStarDev.CloudSync.Presentation` (conflict view models), with their unit and integration tests.
- `CLAUDE.md` still calls the docs the spec until `seed-classify-web`.
