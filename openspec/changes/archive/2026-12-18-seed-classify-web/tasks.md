# Tasks

## 1. Review conflicts

- [x] 1.1 Walk the user through design.md Conflicts for Review W1-W5 and the Open Question on docs 11, 14, 15 and 16, and record each decision in design.md; verify every entry has a recorded decision
- [x] 1.2 Raise a GitHub issue for each follow-up the user wants; verify each issue exists

## 2. Verify specs against tests

- [x] 2.1 Map every `cloudsync/file-classification` scenario to a test (Classification.TestsUnit engine, seeding, suggestions, vocabulary and reclassify tests; `FileClassificationStoreShould`, `ClassifyingItemIndexStoreShould`, `InvalidatingStoresShould`, `TagFilesByPathHandlerShould`,
  `ClassificationCommandsShould`, `ClassificationQueriesShould`, `ReclassifyTrackerShould`, `ClassificationsViewModelShould`, `ClassificationEditingShould`, `ClassificationTransferShould`); record the mapping in design.md Test Evidence and verify the mapped classes pass with
  `dotnet test --project <project> --filter-class "<class>"`
- [x] 2.2 Map every `cloudsync/file-search` scenario to a test (`FileSearchStoreShould`, `FileSearchQueryShould`, `FileSearchQueriesShould`, `SearchViewModelShould`, `SearchViewModelDuplicatesShould`, `DuplicateStoreShould`, `RemoveDuplicateCopiesHandlerShould`, `DuplicateRemovalShould`,
  `SearchThumbnailEndpointShould`, `ThumbnailLoaderShould`); record and verify the same way
- [x] 2.3 Map every `cloudsync/web-client` scenario to a test (`CircuitDispatcherShould`, `ConnectionCircuitHandlerShould`, `WebServiceCollectionExtensionsShould`, `ScreenRoutesShould`, `WebNavigationServiceShould`, `NavMenuShould`, `PageNotFoundShould`, `StatusBarShould`, `MainLayoutShould`,
  `BrowserFilePickerShould`, `ServerFolderPickerShould`, `CssThemeServiceShould`, `SearchThumbnailEndpointShould`); record and verify the same way
- [x] 2.4 List scenarios with no test in design.md as gaps (loopback binding and help links in a new tab are candidates), and correct any scenario the code or a test contradicts; verify `openspec validate seed-classify-web --strict` passes

## 3. Trim docs and repoint CLAUDE.md

- [x] 3.1 Trim `25 cloudsync-file-classification.md` to rationale, pointing at `cloudsync/file-classification` and `cloudsync/file-search`; verify the data model, seed, suggestion, tagging, reclassify and import rules are gone
- [x] 3.2 Trim `26 cloudsync-web-ui-and-shared-presentation.md` to rationale (why share Presentation, why a connection per tab, why localhost only), pointing at `cloudsync/web-client`; verify the per-screen table and slice plan are gone
- [x] 3.3 Update `00 architecture-index.md` entries 25 and 26 to point at the specs, and change `CLAUDE.md` so behaviour is read from `openspec/specs/` and the docs are rationale; verify no line says the docs are the spec
- [x] 3.4 Verify every changed file keeps lines under 300 characters with `dotnet test --project tests/AStarDev.Repository.TestsArchitecture`

## Workflow follow-up

- Archive the change once conflicts and trimmed docs are approved, then verify that the spec links in the docs resolve.
- With this layer archived, every numbered doc with behaviour points at a spec; only the Open Question docs remain as plain docs.
