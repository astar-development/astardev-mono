# Photo and file manager database runbook

How to back up `photos.db` before an update, what to do when an update of the database fails, and how to shrink the file.

The database is `$XDG_DATA_HOME/astardev-photomanager/photos.db`, normally `~/.local/share/astardev-photomanager/photos.db`.
It holds your own work, such as tags you added, albums and people's names, which exist nowhere else.

## Close the app first

The app can go on running in the tray, and the systemd timers open the database too.

1. Stop the timers, if they are installed: `systemctl --user stop astardev-photomanager-wallpaper.timer astardev-photomanager-memories.timer`.
2. Quit the photo and file manager from its tray icon.
3. Check that it has gone: `pgrep -af AStarDev.PhotoAndFileManager` prints nothing.

Afterwards start the app again, and start the timers with the same command and `start` instead of `stop`.

## Back up before an update

An update can change the layout of the database. The app makes no backup itself.

With the app closed, and with free space for one more copy of the file:

```bash
cd ~/.local/share/astardev-photomanager
sqlite3 photos.db ".backup photos-backup.db"
sqlite3 -readonly photos-backup.db 'PRAGMA integrity_check;'
```

The last command must print `ok`. Use `.backup` and not `cp`: recent changes can still be in `photos.db-wal`, which `cp photos.db` leaves out.

To go back, close the app, delete `photos.db`, `photos.db-wal` and `photos.db-shm`, copy the backup to `photos.db`, and start the version of the app that made it.

## The update that makes tags smaller

The `CompactFileTags` migration copies every tag into a table with number keys, checks that none is missing, and drops the old table. It runs once, the first time the new version starts.

Measured on a test library of 500,000 files and 4.4 million tags (a 2.0 GB `photos.db`):

| What | Measured |
| --- | --- |
| Time | 15 to 22 seconds |
| `photos.db-wal`, beside the database | 530 MB |
| Temporary files in `/var/tmp` (or the folder in `SQLITE_TMPDIR` or `TMPDIR`) | 310 MB |
| Growth of `photos.db` | 130 MB |
| Tags and their index | From 1,214 MB to 149 MB |

Have at least 1 GB free. The file does not get smaller until you shrink it, as described below.

Everything happens in one transaction. If it fails, or the app is killed or the power goes, the database stays as it was and the next start tries again.

### It says some tags belong to no file or term

The old table holds tags whose file or term is gone, so they cannot be moved. Nothing was changed. With the app closed and a backup made, list them:

```bash
sqlite3 -readonly photos.db "SELECT * FROM FileTags WHERE ItemId NOT IN (SELECT ItemId FROM Photos) OR TermId NOT IN (SELECT Id FROM Terms);"
```

`Origin` says who added each tag: `User` or `Automatic`. The app shows none of them, because their file or term does not exist.
If you can do without them, delete them with the same condition (`DELETE FROM FileTags WHERE ...`) and start the app again.

## Tags that came from CloudSync

The app copies your terms and tags from CloudSync once, and CloudSync keeps its old ones until you delete them.
Before you do, compare both databases as in [the CloudSync runbook](cloudsync-observability.md#delete-the-old-classification-tables).

## Shrink photos.db

Dropping a table does not shrink the file: SQLite keeps the freed pages and new data reuses them. The app never runs `VACUUM` itself, and this step is optional.

`VACUUM` needs free disk space for two copies of the smaller file: one in `/var/tmp` (or the folder in `SQLITE_TMPDIR` or `TMPDIR`), and one in `photos.db-wal` beside the database.
If you cannot tell how small it will get, allow twice the current size. The backup needs its own space as well.

1. Close the app and back up the database, as described above.
2. Run `sqlite3 photos.db 'VACUUM; PRAGMA integrity_check;'` and check that it prints `ok`.
3. Start the app and the timers again.

The test library went from 2.1 GB to 0.9 GB in 13 to 17 seconds, and needed 0.9 GB in each of the two places.
Tags stay with their files and terms, because the number keys are stored in columns that `VACUUM` does not change.
