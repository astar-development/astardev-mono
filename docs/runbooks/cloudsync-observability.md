# CloudSync observability runbook

How to see what the CloudSync daemon and UI are doing. Design: `docs/architecture/12-observability-and-telemetry-strategy.md`.
The list of metrics and spans below is enforced by `TelemetryContractShould` in `AStarDev.CloudSync.TestsIntegration`;
the single source for the expected names is `TelemetryContract.cs` there.

## Start with the Aspire dashboard

```bash
dotnet run --project apps/Aspire/AStarDev.AppHost
```

- AppHost starts the daemon (resource `CloudSyncDaemon`) and then the UI (resource `CloudSync`), the web UI (`CloudSyncWeb`) and the photo and file manager (`PhotoAndFileManager`); the Wallhaven scraper (`WallhavenScraper`) starts alongside.
- The dashboard opens at `http://localhost:15144` (profile `http`) or `https://localhost:17274` (profile `https`); the login link is printed in the console.
- AppHost passes its dashboard OTLP address to both processes as `OpenTelemetry__OtlpEndpoint`, and Aspire adds `OTEL_SERVICE_NAME`,
  `OTEL_RESOURCE_ATTRIBUTES` and the OTLP API key header. The processes take their resource name and instance id from those, so telemetry
  appears under `CloudSyncDaemon` and `CloudSync`, next to their console output.

## Where to look

| Question | Dashboard page | What to select |
| --- | --- | --- |
| What happened? | Structured logs | Resource `CloudSyncDaemon`; filter on `SyncJobId`, `OperationId`, `ItemId` or `ConflictId` |
| How much? | Metrics | Resource `CloudSyncDaemon`, meter `AStarDev.CloudSync.*`, instrument from the list below |
| How did it happen? | Traces | Resource `CloudSyncDaemon`; open a trace, or follow a log's trace link |

A log written inside a span carries the trace id, so the log row links to its trace and back.

## Run the daemon without AppHost

AppHost and Aspire are not needed. With no OTLP endpoint configured the daemon exports nothing and works as usual.

To watch it anyway, start any OTLP/gRPC receiver, for example the standalone dashboard:

```bash
docker run --rm -p 18888:18888 -p 4317:18889 -e DASHBOARD__FRONTEND__AUTHMODE=Unsecured -e DASHBOARD__OTLP__AUTHMODE=Unsecured mcr.microsoft.com/dotnet/aspire-dashboard:latest
OpenTelemetry__OtlpEndpoint=http://localhost:4317 dotnet run --project apps/desktop/AStarDev.CloudSync/AStarDev.CloudSync.Daemon
```

Open `http://localhost:18888`. The resource is named `astardev-cloudsync-daemon` unless `OTEL_SERVICE_NAME` is set.
The value must be an absolute http or https URI; anything else stops the daemon at start.

## Log levels

The `Logging:LogLevel` section of the daemon's `appsettings.json` sets which messages reach the console and the OTLP exporter.

| Category | Level |
| --- | --- |
| `Default` (including `AStarDev.*`) | Information |
| `Microsoft` | Warning |
| `Microsoft.EntityFrameworkCore.Migrations` | Information, so the "Applying migration" messages still show |
| `Microsoft.Hosting.Lifetime` | Information, so start and stop messages still show |
| `System.Net.Http` | Warning |

Framework warnings and errors always show; framework Information messages such as each EF Core command do not.
The daemon loads `appsettings.json` from its output folder, so the levels apply whatever folder it is started from.

To turn a category up while debugging, set an environment variable named `Logging__LogLevel__<category>`.
The name contains dots, so set it with `env` rather than a plain shell assignment:

```bash
env Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command=Information \
  dotnet run --project apps/desktop/AStarDev.CloudSync/AStarDev.CloudSync.Daemon
```

Under AppHost, add the variable to the `CloudSyncDaemon` resource with `.WithEnvironment(...)`.

## Correlation identifiers

Logs carry these as structured properties (scope or message state): `SyncJobId`, `OperationId`, `ItemId`, `AccountId`, `RemoteItemId`, `ConflictId`.
Spans carry the same ids as tags: `cloudsync.sync_job.id`, `cloudsync.item.id`, `messaging.message.id` (the operation id), `cloudsync.conflict.id`.

One logical operation is one trace: `cloudsync.item.plan` (linked to its `cloudsync.plan` run), `cloudsync.reconcile`, `cloudsync.operation.plan`,
`operations publish`, then `operations process` with `cloudsync.provider.request` and `cloudsync.snapshot.commit`. The queued operation stores its trace parent,
so execution continues the planner's trace even after a restart. A failed operation has an error status and the `error.type` tag on `operations process`.
IPC requests continue the caller's trace: the UI's client span is the parent of the daemon's server span.

State transition log events: 1100 sync started, 1101 sync completed, 1102 conflict detected, 1103 conflict resolved, 1104 delta token refreshed,
1105 delta processing finished, 1106 delta token invalid, 1001 to 1006 operation lifecycle (1002 completed, 1005 failed and dead-lettered).

### Log event ids

Every log message is a `[LoggerMessage]` method in its module's block of event ids. A new message takes the next free id in the block.

| Module | Block |
|--------|-------|
| SyncEngine | 1000 to 1999 |
| IPC | 2000 to 2999 |
| OneDrive | 3000 to 3999 |
| Persistence | 4000 to 4999 |
| Observability | 5000 to 5999 |
| Daemon | 6000 to 6999 |
| UI | 7000 to 7999 |
| SingleInstance | 8000 to 8999 |
| none (the removed Classification module; do not reuse) | 9000 to 9999 |
| Desktop.WindowPlacement (shared by the desktop apps) | 12000 to 12999 |

`LogEventIdsArchitectureTestsShouldEnsure` fails the build when an id is used twice or sits outside its module's block.

## Metrics

| Instrument | Meaning |
| --- | --- |
| `cloudsync.queue.pending`, `cloudsync.queue.running`, `cloudsync.queue.dead_lettered` | Queue depth gauges |
| `cloudsync.queue.operation.duration`, `cloudsync.queue.operation.latency` | Execution time and wait before the first attempt |
| `cloudsync.queue.operation.completed`, `cloudsync.queue.operation.failed` | Operation results, by operation type (failed also by error type) |
| `cloudsync.sync.jobs.active` | Sync jobs running in the background |
| `cloudsync.sync.items_synchronised` | Items brought in step, by operation type |
| `cloudsync.sync.conflicts.open` | Conflicts waiting for the user, as tracked since the daemon started |
| `cloudsync.sync.conflict.resolutions` | Conflicts resolved, by resolution |
| `cloudsync.syncengine.items_indexed`, `cloudsync.syncengine.crawl.duration` | Initial crawl progress and time per scope |
| `cloudsync.performance.reconciliation.duration`, `cloudsync.performance.delta.duration` | Time to plan a job, time to apply a scope's delta pages |
| `cloudsync.provider.requests` | Provider requests by `cloudsync.provider.operation`: delta, upload, download |
| `onedrive.requests`, `onedrive.failures`, `onedrive.rate_limits` | Graph requests, failures, 429 answers |
| `cloudsync.persistence.saves`, `cloudsync.persistence.save.duration` | Database saves and their time |
| `cloudsync.ipc.requests`, `cloudsync.ipc.request.duration`, `cloudsync.ipc.connections` | IPC requests, their time, open connections, by side |

## Spans

`crawl.scope`, `crawl.page`, `cloudsync.plan`, `cloudsync.item.plan`, `cloudsync.reconcile`, `cloudsync.operation.plan`, `operations publish`, `operations process`,
`cloudsync.provider.request`, `cloudsync.snapshot.commit`, `cloudsync.delta.process`, `cloudsync.delta.page`, `cloudsync.conflict.resolve`, `persistence.save`,
`OneDrive.GetChildrenPage`, and one span per IPC message named `<kind> <message type>` (for example `query GetDaemonStatus`).

## What reaches telemetry.db

The Logs and Traces screens read `telemetry.db`, which keeps a sample so per-item spans cannot fill the disk. OTLP export is not sampled.

- Logs at Warning and above, and failed spans, are always stored.
- Logs at Information and below, and other spans, are stored first and then every Nth time, counted per category and event id (logs) or per span name (spans).
- N is `Telemetry:Sampling:StoreEvery` in the daemon's `appsettings.json` (default 10; 1 stores everything). A stored trace can miss some of its spans.
- The hourly prune runs a WAL checkpoint after deleting anything, and `VACUUM` only when more than 25% of the database pages are free. Below that the file keeps its size and new entries reuse the free pages.

## What fills cloudsync.db

`cloudsync.db` holds the sync state, so it grows with the number of files and with recent activity. The large tables are:

| Table | Rows | When rows go |
| --- | --- | --- |
| `Items`, `ItemSnapshots`, `KnownSnapshots`, `FileSearch` | One or a few per file | When the file is no longer tracked |
| `Operations` | One per upload, download, rename or delete | Completed ones after the retention setting (30 days by default); pending, running and dead-lettered ones are never pruned |
| `StagedKnownSnapshots` | One per queued change, waiting for its operation to succeed | When the operation succeeds, or when deselecting its folder discards it |
| `FileLinks`, `Terms`, `Categories` | The tags from when CloudSync classified files; nothing is added any more | A tag when its file is no longer tracked; the rest only when [you delete the tables](#delete-the-old-classification-tables) |

To see the size of each table with its indexes, in MB (it reads the whole file, so a large one takes a while):

```bash
sqlite3 -readonly <path to cloudsync.db> \
  'SELECT s.tbl_name, SUM(d.pgsize) / 1000000 AS mb FROM dbstat AS d JOIN sqlite_schema AS s ON s.name = d.name GROUP BY s.tbl_name ORDER BY mb DESC;'
```

`PRAGMA freelist_count;` gives the number of free pages, which is what a `VACUUM` gives back; multiply it by `PRAGMA page_size;` for bytes.

## Shrinking cloudsync.db

Deleting rows or dropping tables does not shrink the file: SQLite keeps the freed pages and new data reuses them.
CloudSync never runs `VACUUM` on `cloudsync.db` itself, and this step is optional.

`VACUUM` needs free disk space for two copies of the smaller file: one in `/var/tmp` (or the folder in `SQLITE_TMPDIR`), and one in `cloudsync.db-wal` beside the database.
If you cannot tell how small it will get, allow twice the current size. The copy in step 2 needs its own space as well.

1. Stop the daemon, and check that it has gone: `pgrep -af AStarDev.CloudSync.Daemon` prints nothing.
2. Keep a copy of `cloudsync.db` if you do not have one.
3. Run `sqlite3 <path to cloudsync.db> 'VACUUM; PRAGMA integrity_check;'` and check that it prints `ok`.
4. Start the daemon again.

A test library of 500,000 files and 4.6 million tags went from 1.9 GB to 370 MB in about 5 seconds.

## Delete the old classification tables

The photo and file manager holds the terms and tags now. CloudSync keeps its old copy, about 1.3 GB in a large library, until you delete it.
Nothing needs you to: both programs work the same with and without it.

**Deleting cannot be undone, and these tables may be the only place your old tags are.**
**Any difference in the checks below means stop: delete nothing, and keep the backups.**

### 1. Close both programs and back up both databases

Stop the daemon, and close the photo and file manager with its timers as in [its database runbook](photomanager-database.md#close-the-app-first). Both of these must print nothing:

```bash
pgrep -af AStarDev.CloudSync.Daemon
pgrep -af AStarDev.PhotoAndFileManager
```

Then make the backups, with free space for a copy of both files. Both checks must print `ok`:

```bash
mkdir ~/before-delete && cd ~/before-delete
sqlite3 ~/.local/share/astardev-cloudsync/cloudsync.db ".backup cloudsync.db"
sqlite3 ~/.local/share/astardev-photomanager/photos.db ".backup photos.db"
sqlite3 -readonly cloudsync.db 'PRAGMA integrity_check;'
sqlite3 -readonly photos.db 'PRAGMA integrity_check;'
```

### 2. Check that the copy is complete

```bash
sqlite3 -readonly photos.db "SELECT json_extract(Value, '$.State') FROM Settings WHERE Key = 'Classification:Copy';"
```

It must print `Complete`. With `NotNeeded`, nothing or anything else, the tags were not all copied: stop.

### 3. Compare the counts and contents

This reads the backups only. It compares each term and each of your tags by identity, category and text:

```bash
sqlite3 -readonly -box cloudsync.db <<'SQL'
ATTACH 'photos.db' AS photos;
CREATE TEMP TABLE OldTerms AS SELECT t.Id, lower(c.Name) AS Category, t.Text FROM main.Terms t JOIN main.Categories c ON c.Id = t.CategoryId;
CREATE TEMP TABLE NewTerms AS SELECT t.Id, lower(c.Name) AS Category, t.Text FROM photos.Terms t JOIN photos.Categories c ON c.Id = t.CategoryId;
CREATE TEMP TABLE OldTags AS SELECT l.ItemId, t.* FROM main.FileLinks l JOIN OldTerms t ON t.Id = l.TermId WHERE l.Origin = 'User';
CREATE TEMP TABLE NewTags AS SELECT p.ItemId, n.* FROM photos.FileTags f JOIN photos.Photos p ON p.FileKey = f.FileKey JOIN photos.Terms t ON t.TermKey = f.TermKey JOIN NewTerms n ON n.Id = t.Id WHERE f.Origin = 'User';
CREATE TEMP TABLE MissingTerms AS SELECT * FROM OldTerms EXCEPT SELECT * FROM NewTerms;
CREATE TEMP TABLE MissingTags AS SELECT * FROM OldTags EXCEPT SELECT * FROM NewTags;
SELECT 'terms' AS What, (SELECT count(*) FROM OldTerms) AS CloudSync, (SELECT count(*) FROM NewTerms) AS Photos, (SELECT count(*) FROM MissingTerms) AS Missing
UNION ALL SELECT 'user tags', (SELECT count(*) FROM OldTags), (SELECT count(*) FROM NewTags), (SELECT count(*) FROM MissingTags);
SELECT * FROM MissingTerms LIMIT 20;
SELECT i.LocalPath, m.Category, m.Text FROM MissingTags m JOIN main.Items i ON i.Id = m.ItemId LIMIT 20;
SQL
```

- `Missing` must be 0 in both rows, and nothing may be listed below them. Anything else means stop.
  A term or tag is missing when CloudSync has it and the photo and file manager does not, or has it with another text or category.
- `Photos` may only be higher than `CloudSync` by what was added in the photo and file manager since the copy: the shipped terms, and tags from you, the scraper, places, people and AI. If it is lower, or higher by more than that explains, stop.

A stop does not always mean that something was lost.
A term or tag you changed or removed in the photo and file manager after the copy shows as missing, and so does a tag on a file that is stored nowhere any more.
The lists show at most 20 rows; raise both limits to see every one. Go on only when you know the cause of every row and can do without it.

### 4. Delete the tables

With both programs still closed:

```bash
sqlite3 -bail ~/.local/share/astardev-cloudsync/cloudsync.db "BEGIN; DROP TABLE FileLinks; DROP TABLE Terms; DROP TABLE Categories; COMMIT;"
```

Shrink the file with `VACUUM` as described in [Shrinking cloudsync.db](#shrinking-cloudsyncdb); step 2 there is already done.
Start both programs, and check that a few of your tags are still on their photos.
Keep the backups until you are sure. To go back, stop the daemon, delete `cloudsync.db`, `cloudsync.db-wal` and `cloudsync.db-shm`, and copy the backup to `cloudsync.db`.

## Adding telemetry

Add the instrument or span name to `TelemetryContract.cs` in `AStarDev.CloudSync.TestsIntegration`, make `TelemetryRun` drive it, and update this runbook.
Domain must stay free of telemetry types; modules other than Observability use only `System.Diagnostics` and are collected by the `AStarDev.CloudSync.*` name pattern.
