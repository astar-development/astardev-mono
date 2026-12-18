# Tasks

## 1. Review conflicts

- [x] 1.1 Walk the user through design.md Conflicts for Review E1-E13 and record each decision (accept code, or raise a follow-up) in design.md; verify every entry has a recorded decision
- [x] 1.2 Raise a GitHub issue for each follow-up the user wants (E1, E5 and E9 are candidates) and link it from its entry; verify each issue exists

## 2. Verify specs against tests

- [x] 2.1 Map every `cloudsync/operation-execution` scenario to a test (`OperationQueueShould`, `OperationSchedulerShould`, `QueueRecoveryStageShould`, `FolderDeleteShould` and the operation store tests); record the mapping in design.md and verify the mapped classes pass with `dotnet test --project
  <project> --filter-class "<class>"`
- [x] 2.2 Map every `cloudsync/sync-scopes` scenario to a test (`ScopeCoverageShould`, `ScopeBoundaryShould`, `SyncScopeStoreShould` and the scope-change tests); record and verify the same way
- [x] 2.3 Map every `cloudsync/crawl-and-delta` scenario and the `cloudsync/reconciliation` delta to a test (`InitialCrawlShould`, `DeltaProcessingShould`, `FolderDeleteShould`, `FolderRenameShould`, `BootstrapShould`, planning-round tests); record and verify the same way
- [x] 2.4 Map every `cloudsync/daemon-ipc` scenario to a test (`AStarDev.CloudSync.IPC.TestsUnit`, daemon startup tests, Presentation connection tests); record and verify the same way
- [x] 2.5 Map every `cloudsync/cloud-provider` scenario to a test (`AStarDev.CloudSync.OneDrive.TestsUnit`, `ExecutorsShould`, a fake-provider engine test); record and verify the same way
- [x] 2.6 List scenarios with no test in design.md as follow-ups, and correct any scenario the code or a test contradicts; verify `openspec validate seed-execution --strict` passes

## 3. Trim docs to rationale

- [x] 3.1 Trim `docs/architecture/05 operation-execution-pipeline.md` to rationale (why durable, why idempotent, why executors are dumb, why fair share), pointing at `cloudsync/operation-execution`; verify the state machine, retry rules and folder-removal table are gone
- [x] 3.2 Trim `06 initial-crawl-and-delta-synchronisation.md` to rationale (why delta mode, why metadata first, why a resumable crawl, why remote deletes keep files on disk), pointing at `cloudsync/crawl-and-delta` and `cloudsync/sync-scopes`; verify no behaviour rule remains
- [x] 3.3 Trim `07 daemon-and-ui-ipc-contract.md`: keep the principles and the message catalogue, labelled as a reference that is not normative, and move framing, failure replies, the startup gate and reconnection out to `cloudsync/daemon-ipc`; verify the conflict workflow section is kept for
  `seed-safety`
- [x] 3.4 Trim `09 provider-abstraction-and-onedrive-integration.md` to rationale (why providers only access, why a closed error set), pointing at `cloudsync/cloud-provider`; verify the outdated contract listing is gone
- [x] 3.5 Remove the `SyncScopes`, `RemovedFolders` and remote-delete notes that doc 01 routed here, leaving the table shapes with a pointer to the specs; verify doc 01 states no scope or folder-removal rule
- [x] 3.6 Update `00 architecture-index.md` entries 5, 6, 7 and 9 to point at the specs, and verify every trimmed doc keeps lines under 300 characters with `dotnet test --project tests/AStarDev.Repository.TestsArchitecture`

## Workflow follow-up

- Archive the change once conflicts and trimmed docs are approved, then verify that the spec links in the docs resolve.
- Start `seed-safety` (docs 08, 10, 12, 21), which also takes the conflict workflow from doc 07.
