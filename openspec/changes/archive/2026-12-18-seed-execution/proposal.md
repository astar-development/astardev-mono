# Proposal

## Why

`seed-sync-core` proved the format: CloudSync behaviour now moves from `docs/architecture/` into OpenSpec specs, one layer at a time, with the code winning over the docs.
This change seeds the execution layer (docs 05, 06, 07 and 09) and the doc 01 content routed to it (sync scopes, `RemovedFolders`, remote deletes that turn a row local-only).

## What Changes

- Seed specs from `05 operation-execution-pipeline.md`, `06 initial-crawl-and-delta-synchronisation.md`, `07 daemon-and-ui-ipc-contract.md` and `09 provider-abstraction-and-onedrive-integration.md`.
- Seed the sync-scope and removed-folder content of `01 cloudsync-sync-state-model.md` that `seed-sync-core` routed here.
- Each requirement describes behaviour as built and tested; where a doc and the code disagree, the code wins.
- Every doc/code conflict is listed in `design.md` for review, with the doc's claim, the code's behaviour and the evidence.
- Doc intent never built is left out of the specs, including Files On-Demand, which doc 06 marks post-MVP.
- Trim docs 05, 06, 07 and 09 to rationale and point each at its spec; remove the routed scope content from doc 01.
- No application code changes.

## Capabilities

### New Capabilities

- `cloudsync/operation-execution`: the durable operation queue: operation states, scheduling and priorities, retries, rate limits and the dead-letter queue, crash recovery, per-item and per-account limits, pausing, guarded local deletes and pruning.
- `cloudsync/sync-scopes`: which remote folders a sync job covers: selected and excluded scopes, most-specific-scope coverage, and the guarantee that nothing outside every scope is uploaded or deleted locally.
- `cloudsync/crawl-and-delta`: the initial crawl and steady-state delta sync: metadata first, incremental availability, the delta token lifecycle, recovery after a spent token, remote folder renames and moves, and remote folder deletes with the removal of their emptied local folders.
- `cloudsync/daemon-ipc`: the contract between the daemon and its UI clients: transport, commands, queries, events, progress reporting, the connection lifecycle, failure handling and security.
- `cloudsync/cloud-provider`: what any cloud provider must offer the sync engine: the provider contract, remote identity, delta results, upload results, folder path lookup, and translating provider failures into errors.

### Modified Capabilities

- `cloudsync/reconciliation`: adds the requirement that a bootstrap mode applies to a job's first plan only (doc 06). No existing requirement changes.

Remote deletes that leave a file local-only are specified in `cloudsync/crawl-and-delta`, so `cloudsync/sync-state` is unchanged.

## Impact

- New specs under `openspec/specs/cloudsync/` when the change is archived.
- `docs/architecture/` docs 05, 06, 07 and 09 are trimmed to rationale; doc 01 loses its routed scope content; `00 architecture-index.md` entries 5, 6, 7 and 9 point at the specs.
- Code read to check behaviour, not changed: `AStarDev.CloudSync.SyncEngine` (`Operations`, `Crawling`), `AStarDev.CloudSync.Persistence` (operation, scope and item stores), `AStarDev.CloudSync.IPC`, `AStarDev.CloudSync.Daemon`, `AStarDev.CloudSync.Ports`,
  `AStarDev.CloudSync.OneDrive` and `AStarDev.CloudSync.FakeProvider`, with their unit and integration tests.
- `CLAUDE.md` still calls the docs the spec until `seed-classify-web`.
