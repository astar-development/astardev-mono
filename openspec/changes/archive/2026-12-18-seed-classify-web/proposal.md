# Proposal

## Why

Four layers have moved CloudSync's behaviour from `docs/architecture/` into OpenSpec specs, with the code winning over the docs.
This last layer seeds file classification and the Search screen built on it (doc 25), and the localhost web client (doc 26).
It also completes the move: `CLAUDE.md` still tells readers the docs are the spec.

## What Changes

- Seed specs from `25 cloudsync-file-classification.md` and `26 cloudsync-web-ui-and-shared-presentation.md`.
- Specify classification as built: categories and terms, the shipped seed, classifying files as they sync, suggestions, tags from other programs by local path, reclassifying the whole index, and export and import.
- Specify the Classifications and Search screens that `seed-ux` left here, including duplicate groups and thumbnails.
- Specify what the web client guarantees beyond the shared Presentation behaviour already specified: localhost only, one daemon connection per browser tab, routes and deep links, and its platform adapters (downloads, uploads, server folder picker, help links, thumbnails).
- Each requirement describes behaviour as built and tested; where a doc and the code disagree, the code wins.
- Every doc/code conflict is listed in `design.md` for review, with the doc's claim, the code's behaviour and the evidence.
- Doc intent never built is left out of the specs; doc 26's spike findings and slice plan are history, not behaviour.
- Trim docs 25 and 26 to rationale and point each at its spec.
- Change `CLAUDE.md` so behaviour is read from `openspec/specs/` and the docs are rationale.
- No application code changes.

## Capabilities

### New Capabilities

- `cloudsync/file-classification`: categories, terms and file links; the seed and its versions; classification during crawl and delta; suggestions; tagging and untagging files by local path for other programs; reclassify; export and import of the vocabulary; and the Classifications screen.
- `cloudsync/file-search`: the Search screen: finding files of every account by category, term, name and size, groups of byte-identical copies, and thumbnails that never read an online-only file.
- `cloudsync/web-client`: the localhost Blazor client: binding and access, per-tab connection and event dispatch, routes, deep links and not-found, and the web platform adapters.

### Modified Capabilities

- None expected. If the web client changes a shared guarantee in an existing UX spec, the conflict is listed instead of editing that spec.

## Impact

- New specs under `openspec/specs/cloudsync/` when the change is archived.
- `docs/architecture/` docs 25 and 26 are trimmed to rationale; `00 architecture-index.md` entries 25 and 26 point at the specs.
- `CLAUDE.md` line 15 stops calling the docs "spec".
- Code read to check behaviour, not changed: `AStarDev.CloudSync.Classification`, the classification parts of Persistence, IPC and Daemon, `AStarDev.CloudSync.Presentation` (Classifications, Search), `AStarDev.CloudSync.Web`, with their unit and integration tests.
- Module boundaries and architecture rules in doc 26 (and docs 11 and 15) stay as docs, enforced by NetArchTest; they are not behaviour specs.
- Docs 11, 14, 15 and 16 stay outside the specs; whether any of them needs a spec is listed as a follow-up.
