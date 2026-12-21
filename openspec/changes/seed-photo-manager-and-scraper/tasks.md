# Tasks

## 1. Review conflicts

- [ ] 1.1 Walk the user through design.md Conflicts for Review W1-W8 and P1-P3, and record each decision in design.md; verify every entry has a recorded decision
- [ ] 1.2 Raise a GitHub issue for each follow-up the user wants (such as P1's settings control or P2's doc comment fix); verify each issue exists

## 2. Verify specs against tests

- [ ] 2.1 Map every `wallhaven-scraper/*` scenario to a test in `AStarDev.WallhavenScraper.TestsUnit` or `.TestsIntegration`; record the mapping in design.md Test Evidence and verify the mapped classes pass with `dotnet test --project <project> --filter-class "<class>"`
- [ ] 2.2 Map every `photo-manager/app-shell`, `statistics-dashboard`, `photo-index`, `photo-browsing`, `timeline`, `map` and `photo-search` scenario to a test in `AStarDev.PhotoManager.TestsUnit`; record and verify the same way
- [ ] 2.3 Map every `photo-manager/duplicate-review`, `cleanup-review`, `storage-report`, `events-and-trips` and `albums-and-export` scenario to a test; record and verify the same way
- [ ] 2.4 Map every `photo-manager/people`, `ai-tagging`, `places`, `memories`, `wallpaper`, `background-schedule` and `videos` scenario to a test; record and verify the same way
- [ ] 2.5 List scenarios with no test in design.md as gaps, and correct any scenario the code or a test contradicts; verify `openspec validate seed-photo-manager-and-scraper --strict` passes

## 3. Point the docs at the specs

- [ ] 3.1 Add a note at the top of `docs/prds/wallhaven-scraper.md` and `docs/prds/wallhaven-scraper-ui-refresh.md` that the `wallhaven-scraper/*` specs are now the source of truth; verify the PRDs are otherwise unchanged
- [ ] 3.2 Point `docs/runbooks/photomanager-schedule.md` at `photo-manager/background-schedule` for the behaviour it relies on; verify the runbook's steps are unchanged
