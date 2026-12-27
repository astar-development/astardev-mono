# Tasks

Each group is one pull request, merged in order unless it says otherwise. Groups 4, 5, 6 and 8 can run in parallel after group 3.

## 1. CloudSync daemon: what the photo manager needs

- [x] 1.1 Add the other-files option and each file's kind to `ListImageFiles`; verify with `ImageFileStoreShould` and the daemon's image query tests
- [x] 1.2 Add a temporary query that pages through user tags by item and term id, with the total on the first page; verify with store and handler tests, including a full page fitting one IPC frame

## 2. Photo manager: index every file

- [x] 2.1 Add `Kind` to `Photos` with the query filter that hides other files, and list every file once after the upgrade; verify with `PhotoIndexSyncShould`, including that a photo's metadata and marks survive
- [x] 2.2 Check every raw SQL query and background worker against the filter; verify with a test that indexes one document and runs every screen's stored queries and the queue every photo worker shares

## 3. Photo manager: classification storage and engine

- [x] 3.1 Add the `Categories`, `Terms` and `FileTags` tables and their store; verify with store tests for user tags surviving an automatic replace and for tags leaving with their file
- [x] 3.2 Move the engine, seed, word lists, suggestions, reclassify and vocabulary transfer with their unit tests, using the photo manager's types; verify the moved tests pass and a CloudSync export file imports
- [x] 3.3 Classify files after each index page, and reclassify at startup when needed, both switched off until group 7; verify with tests for failure, cancellation and a vocabulary change during a run

## 4. Photo manager: search and statistics

- [x] 4.1 Answer search from the index with every filter and order in `photo-manager/file-search`; verify with query tests and a volume test on 500,000 files that each search takes under a second
- [x] 4.2 Work out the dashboard's statistics from the index; verify with tests that give the same results as CloudSync's `FileStatisticsStoreShould` cases
- [x] 4.3 Add size, modified date and order to the search screen, and show other files by type, in en-GB and es-ES; verify with view model tests

## 5. Photo manager: Classifications screen

- [x] 5.1 Add the terms list, term files, and category and term editing, in en-GB and es-ES; verify with view model tests for refused changes and reversed order
- [x] 5.2 Add suggestions, reclassify with progress, export and import; verify with view model tests

## 6. Photo manager: tagging by path

- [x] 6.1 Create `AStarDev.PhotoManager.Contracts` with the tag, untag and result messages; verify the solution builds and an architecture test keeps it free of the app
- [x] 6.2 Serve them on the photo manager's own socket, open to the user only; verify with tests over a real socket for tagged, not yet known, outside, and CloudSync stopped

## 7. Cut-over

- [x] 7.1 Copy categories, terms and user tags from CloudSync once, resuming after an interruption and showing sent and stored counts; verify with tests for interruption, daemon stopped, counts that differ and CloudSync without classification
- [x] 7.2 Store place, people and AI tags directly, read the AI vocabulary locally, and use the tag tables for album rules and memories; verify with the existing sender, tagger, album and memory tests, changed to need no daemon
- [x] 7.3 Switch on classification, local search and local statistics, and drop the three JSON columns; verify with tests that both work with the daemon stopped
- [x] 7.4 Send the scraper's tags to the photo manager and set its socket in Aspire; verify with `PendingTagSender` tests and a scraper-to-photo-manager integration test
- [x] 7.5 Run the whole cut-over against a seeded database of 500,000 files and 1 million user tags; verify sent and stored counts match and record the time taken in the pull request

## 8. Photo manager: remove duplicates

- [x] 8.1 Let exact duplicates cover every file, and choose copies in exact sets, with the rules in `photo-manager/duplicate-removal`; verify with view model tests for the last copy, a copy another set keeps and an online-only copy
- [x] 8.2 Compare bytes, move to the trash with `gio trash` and show each result; verify with tests for a changed copy, a link, one failure of three and no trash support, using temporary files only

## 9. Owner check before anything is dropped

- [x] 9.1 Owner: compare the sent and stored counts, spot-check known tags and searches, and keep a copy of `cloudsync.db`; verified by the owner's written go-ahead on the group 10 pull request

## 10. CloudSync: remove the screens

- [x] 10.1 Remove the Classifications and Search screens, thumbnails, import picker and their texts from Presentation, UI and Web; verify navigation, route and localisation tests with eight destinations
- [x] 10.2 Update architecture docs 19 and 26; verify no doc names a removed screen

## 11. CloudSync: remove classification, search and statistics

- [x] 11.1 Remove the handlers, IPC messages, ports, stores, startup step and its text, seed, error codes and the search thumbnail settings, and the `Classification` project with its tests; verify the architecture tests and a full build pass
- [x] 11.2 Add the migration that drops the classification tables, their triggers and the category columns of `FileSearch`; verify on a seeded pre-migration database that files, sync state and the change cursor survive and the listing still works
- [x] 11.3 Update architecture docs 00, 07, 11, 15 and 25, the observability runbook (with the `VACUUM` step), `CLAUDE.md` and the website's error catalogue; verify the repository and website tests pass

## Workflow follow-up

- Archive this change, which retires `cloudsync/file-classification` and `cloudsync/file-search`; then reword the Purpose of `cloudsync/file-statistics` and `cloudsync/web-client`.
