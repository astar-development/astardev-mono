# Proposal

## Why

The five seed layers covered every numbered doc that describes behaviour, but two parts of CloudSync have code and no spec.
The PhotoManager depends on the daemon's file statistics and image listing over IPC (epic #622), and nothing states that contract.
The daemon's startup sequence decides what is recovered and when the UI may connect, and it is only described in doc 14, which stayed a doc.

## What Changes

- Specify the file statistics and image listing queries as built, for any client of the daemon: what `GetFileStatistics` reports and how `ListImageFiles` pages and filters.
- Specify the daemon startup sequence as built: its stages and their order, state and queue recovery on start, startup progress, and what happens when a stage fails.
- Each requirement describes behaviour as built and tested; where doc 14 and the code disagree, the code wins.
- Every doc/code conflict is listed in `design.md` for review, with the doc's claim, the code's behaviour and the evidence.
- Trim the startup behaviour in doc 14 to rationale and point it at the spec; composition and DI rules stay in the doc.
- Autostart and systemd user units are not built, so they get no spec; this is listed as a follow-up for a sail.
- No application code changes.

## Capabilities

### New Capabilities

- `cloudsync/file-statistics`: the read-only queries other programs use over IPC: file statistics (counts and sizes by category and type, size bands, largest files, new files per day) and the paged image and video file listing.
- `cloudsync/daemon-startup`: the daemon's start: the staged sequence from process start to accepting connections, recovery of state and of the operation queue, startup progress and failure reporting.

### Modified Capabilities

- None expected. Where startup touches an existing spec (`daemon-ipc`, `error-recovery`, `observability`), the overlap or conflict is listed instead of editing that spec.

## Impact

- New specs under `openspec/specs/cloudsync/` when the change is archived.
- `docs/architecture/14 solution-startup-and-composition.md` loses its startup behaviour to the spec; `00 architecture-index.md` entry 14 points at it.
- Code read to check behaviour, not changed: `AStarDev.CloudSync.IPC` (`Statistics`, `Images`, `Diagnostics/StartupStep`), `AStarDev.CloudSync.Daemon` (`Statistics`, `Images`, `Startup`), with their unit and integration tests, and the PhotoManager's IPC client as a consumer.
