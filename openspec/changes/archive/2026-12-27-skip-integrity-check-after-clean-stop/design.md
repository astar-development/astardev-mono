# Design

## Decisions

### A leftover write-ahead log means the last stop was not clean

SQLite deletes `cloudsync.db-wal` when the last connection closes properly, and leaves it after a crash, a kill or a power cut.
Startup looks for that file before it opens the database.
A flag written by the daemon at shutdown was rejected: it needs a hook after every other service has stopped, and it says nothing SQLite does not already say.
If another program opens and closes the database after a crash, SQLite removes the file and the next start counts as clean.

### The time of the last pass is kept beside the database

`cloudsync.db.checked` holds the time the last check passed.
It is not a row in the database, because it is read before the database is trusted, and it must be forgotten when the database is corrupt.
It is deleted before a check starts and written only when the check passes, so an interrupted or failed check runs again.
A time in the future does not count, so a clock that was wrong cannot put the check off for longer than 7 days.
The file is not tied to one database file: after replacing `cloudsync.db` by hand, delete `cloudsync.db.checked` to force a check.

### Why not a larger cache or a lighter check

Measured on a copy of the owner's 2.9 GB database:

| Check | Idle machine | Limited to 600 MB of memory |
| --- | --- | --- |
| Full check, 2 MB cache | 92 s | 519 s |
| Full check, 64 MB cache | 86 s | over 540 s |
| Full check, 256 MB cache | 82 s | over 540 s |
| `quick_check`, 2 MB cache | not measured | over 200 s |
