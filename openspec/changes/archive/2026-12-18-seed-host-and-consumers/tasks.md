# Tasks

## 1. Review conflicts

- [x] 1.1 Walk the user through design.md Conflicts for Review H1-H7 and record each decision in design.md; verify every entry has a recorded decision
- [x] 1.2 Raise a GitHub issue for each follow-up the user wants; verify each issue exists

## 2. Verify specs against tests

- [x] 2.1 Map every `cloudsync/daemon-startup` scenario to a test (`StartupSequenceShould`, `StartupHostedServiceShould`, `StartupErrorShould`, `ProcessStartStageShould`, `StatusChannelStageShould`, `StartupProgressShould`, `InfrastructureInitialisationStageShould`, `StateRecoveryShould`,
  `QueueRecoveryStageShould`, `BackgroundServicesStageShould`, `IpcHostedServiceShould`); record the mapping in design.md Test Evidence and verify the mapped classes pass with
  `dotnet test --project <project> --filter-class "<class>"`
- [x] 2.2 Map every `cloudsync/file-statistics` scenario to a test (`FileStatisticsQueryShould`, `FileStatisticsStoreShould`, `FileStatisticsQueriesShould`, `FileStatisticsMessagesShould`, `ImageFilesQueryShould`, `ImageFileStoreShould`, `ImageFilesQueriesShould`, `ImageFilesVolumeShould`,
  `ImageFileMessagesShould`); record and verify the same way
- [x] 2.3 List scenarios with no test in design.md as gaps (stored pause at start, one job failing to resume, recovery mode in background services, and disabled jobs not resumed are candidates),
  and correct any scenario the code or a test contradicts; verify `openspec validate seed-host-and-consumers --strict` passes

## 3. Trim docs

- [x] 3.1 Replace the Startup Sequence section of `14 solution-startup-and-composition.md` with a pointer to `cloudsync/daemon-startup` and the rationale (why the lock comes before the status channel, why handlers are mapped last), and apply the H5 decision; verify no stage steps remain
- [x] 3.2 Update `00 architecture-index.md` entry 14 with a Behaviour line pointing at `cloudsync/daemon-startup`, (the index had no entry 14, so one was added) and name `cloudsync/file-statistics` there, as it has no doc; links resolve once the change is archived
- [x] 3.3 Verify every changed file keeps lines under 300 characters with `dotnet test --project tests/AStarDev.Repository.TestsArchitecture`

## Workflow follow-up

- Archive the change once conflicts and the trimmed doc are approved, then verify that the spec links in the docs resolve.
