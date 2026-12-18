# Tasks

## 1. Review conflicts

- [x] 1.1 Walk the user through design.md Conflicts for Review S1-S12 and record each decision (accept code, or raise a follow-up) in design.md; verify every entry has a recorded decision
- [x] 1.2 Raise a GitHub issue for each follow-up the user wants (none wanted: every entry accepted) and link it from its entry; verify each issue exists

## 2. Verify specs against tests

- [x] 2.1 Map every `cloudsync/conflict-resolution` scenario to a test (`ConflictResolutionShould`, `ConflictResolverShould`, `KeepBothShould`, `ResolveConflictShould`, `ConflictQueryShould`, `ConflictStoreShould`, `ConflictsViewModelShould`); record the mapping in design.md Test Evidence
  and verify the mapped classes pass with `dotnet test --project <project> --filter-class "<class>"`
- [x] 2.2 Map every `cloudsync/error-recovery` scenario to a test (`ErrorCodeShould`, `ErrorLinksShould`, `ErrorsArchitectureTestsShouldEnsure`, `IntegrityCheckShould`, `DatabaseHealthCheckShould`, `DaemonServiceCollectionExtensionsShould`,
  `TagFilesByPathHandlerShould`, `ReauthenticationMarkerShould`, `StateRecoveryShould`, `ProviderHealthCheckShould`, `PhysicalLocalFileStoreShould`); record and verify the same way
- [x] 2.3 Map every `cloudsync/observability` scenario to a test (`LoggingArchitectureTestsShouldEnsure`, `LogEventIdsArchitectureTestsShouldEnsure`, `CorrelationScopeShould`, `TelemetryRegistrationShould`, `TelemetryOptionsShould`, `TelemetryContractShould`,
  `TracingShould`, `IpcTelemetryShould`, `SyncMetricsShould`, `QueueMetricsShould`, `PerformanceMetricsShould`, `EventJournalStoreShould`, `TelemetryStoreShould`, `TelemetrySpanListenerShould`, `CrawlProgressThrottleShould`); record and verify the same way
- [x] 2.4 List scenarios with no test in design.md as gaps (a refused busy item and a failed keep-both copy are likely), and correct any scenario the code or a test contradicts; verify `openspec validate seed-safety --strict` passes

## 3. Trim docs to rationale

- [x] 3.1 Trim `docs/architecture/08 conflict-resolution-ux.md` to rationale (why conflicts beat guessing, why keep both is the safe default, why a journal entry is the lasting record), pointing at `cloudsync/conflict-resolution`; verify the lifecycle, actions and safety rules are gone
  and no text promises that keep local or keep remote is reversible (S3)
- [x] 3.2 Trim `21 conflict-resolution-screens-ux.md` to the screen intent `seed-ux` needs, pointing at `cloudsync/conflict-resolution`; verify it states no resolution rule and drops the claim that the alternative version is never destroyed (S3)
- [x] 3.3 Trim `10 error-handling-and-recovery-strategy.md` to rationale (errors are expected, recover before failing, explain rather than hide), pointing at `cloudsync/error-recovery`, `cloudsync/operation-execution` and `cloudsync/cloud-provider`; verify no recovery rule or retry
  number remains and the expired sign-in text matches S4 (account marked, operations dead-letter, no pause)
- [x] 3.4 Trim `12-observability-and-telemetry-strategy.md` to rationale (why OpenTelemetry, why correlation identifiers, why the daemon owns progress, why Aspire is optional), pointing at `cloudsync/observability`; verify no metric list or logging rule remains
- [x] 3.5 Replace the "Conflict Workflow" section of `07 daemon-and-ui-ipc-contract.md` with a pointer to `cloudsync/conflict-resolution`; verify doc 07 states no conflict rule
- [x] 3.6 Update `00 architecture-index.md` entries 8, 10, 12 and 21 to point at the specs, and verify every trimmed doc keeps lines under 300 characters with `dotnet test --project tests/AStarDev.Repository.TestsArchitecture`

## Workflow follow-up

- Archive the change once conflicts and trimmed docs are approved, then verify that the spec links in the docs resolve.
- Start `seed-ux` (docs 13, 17-20, 22-24), which takes the conflict screens, notifications and audit screen left out here.
