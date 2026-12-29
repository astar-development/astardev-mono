# Crawl and delta

Defines how CloudSync learns the remote state of its scopes: a resumable initial crawl that records metadata only, then steady-state delta processing, including recovery from a spent delta token and the handling of remote folder renames and deletes.

## Initial crawl is resumable
The initial crawl SHALL list each scope page by page, storing each page together with a checkpoint, so a restart continues from the last stored page instead of starting again.
No more than one page SHALL be held in memory.

### Example: Restart mid-crawl
- **GIVEN** a crawl interrupted after some pages were stored
- **WHEN** the crawl runs again
- **THEN** it continues from the checkpoint without listing stored pages again

### Example: Completed scope
- **WHEN** a scope's crawl already completed
- **THEN** it is not crawled again

## Crawl records metadata only
The crawl SHALL record each item's identity, path, size, modified time, ETag and parent, and SHALL NOT download content.
CloudSync SHALL stay usable while a crawl runs and SHALL report crawl progress with a total.

### Example: Progress while crawling
- **WHEN** a crawl is running
- **THEN** progress events report items indexed and the total

## One failing scope does not stop the others
A scope whose crawl fails SHALL NOT stop other scopes.
A transient crawl failure SHALL be retried.

### Example: One scope fails
- **WHEN** one scope's crawl fails permanently
- **THEN** the other scopes are still crawled

## Delta mode after the crawl
When a scope's crawl completes, CloudSync SHALL store a delta token and from then on SHALL apply the provider's delta pages instead of crawling.
Delta processing SHALL only record remote state; it SHALL queue no operation itself.

### Example: Crawl completes
- **WHEN** a scope's enumeration completes
- **THEN** a delta token is stored for it

### Example: Delta applied
- **WHEN** a delta page reports created, modified, deleted and renamed items
- **THEN** the stored remote state reflects each change

## Delta token advances only with its page
Each delta page SHALL be stored together with the token that follows it, so a failure keeps the previous token and the next run asks again from there.
Only the token of the last page SHALL be kept as the delta token.

### Example: Failure mid-delta
- **WHEN** applying a delta page fails
- **THEN** the stored token is still the one before that page

## A spent token reindexes only its scope
When the provider rejects a delta token as spent, CloudSync SHALL list that scope again and store a new token, leaving other scopes alone, with no application reset.

### Example: Token rejected
- **WHEN** the provider rejects a scope's delta token
- **THEN** that scope is listed again and gets a new token, and other scopes are untouched

## Planning follows delta processing
Planning SHALL follow each round of delta processing.
A job whose last plan succeeded SHALL be planned again only after a write that can change the plan; the first round after a job starts, and every round after a failed plan, SHALL plan.

### Example: Nothing changed
- **GIVEN** a job whose last plan succeeded
- **WHEN** a delta round stores no change
- **THEN** the job is not planned again

## Remote deletes keep files still on disk
A remote delete SHALL cover the reported item and every item linked below it by provider parent id, never by path.
A deleted file with a local observation SHALL become local-only, keeping its local observation and baseline; one with none SHALL be removed.

### Example: Unchanged file under a deleted folder
- **WHEN** the remote deletes a folder holding an unchanged synchronised file
- **THEN** the local file is deleted without a rescan and nothing is uploaded later

### Example: Changed file under a deleted folder
- **WHEN** the remote deletes a folder holding a locally changed file
- **THEN** a keep-delete conflict is raised instead of deleting the file

### Example: Untracked file
- **WHEN** the remote deletes a folder holding a local file that was never synchronised
- **THEN** that file is never deleted

## Local folders of a remote folder delete are removed when empty
CloudSync SHALL record every folder a remote delete removes and, once no queued, running or dead-lettered work or open conflict remains at or below it, SHALL remove the local folder only if it is empty, deepest first, never recursively.
The record SHALL survive a restart.

### Example: Folder emptied by the deletes
- **WHEN** every file under a remotely deleted folder has been deleted locally
- **THEN** the empty local folders are removed

### Example: Folder holds an untracked file
- **WHEN** the local folder still holds an untracked file
- **THEN** the folder is kept and the record dropped

### Example: Conflict below the folder
- **WHEN** a conflict is open for a file under the folder
- **THEN** the folder is kept until the conflict is resolved

### Example: Link or outside scope
- **WHEN** the folder is a symbolic link, reached through one, or outside every scope
- **THEN** the disk is left alone

## Remote folder renames move the local folder once
When the provider reports a folder renamed or moved, CloudSync SHALL rewrite the paths of the folder, its descendants by parent id, their baselines and any scopes at or below it, and SHALL move the local folder once before planning.
While the move is owed, the job SHALL be neither planned nor run.

### Example: Folder renamed
- **WHEN** the remote renames `Reports` to `Archive`
- **THEN** every descendant path changes and the local folder is moved once, not re-downloaded

### Example: Target occupied
- **WHEN** the local target folder already exists
- **THEN** nothing is moved, replaced or merged, no operation runs, and the move is retried next round

### Example: Folder became a link
- **WHEN** the local folder has become a symbolic link
- **THEN** it is not moved

## A single-file scope is read on its own
Each round, CloudSync SHALL read the file of a single-file scope instead of listing a folder, and SHALL record a change only when the file differs from the last round.
It SHALL treat the file as deleted only when nothing has its id and no file is at its path.
A renamed file SHALL be moved locally under the same rules as a renamed folder.

### Example: File unchanged
- **WHEN** the file is as it was in the last round
- **THEN** nothing is recorded and the job is not planned again

### Example: Provider unreachable
- **WHEN** the file cannot be read
- **THEN** the round keeps the last known state and nothing is deleted

### Example: Folder above the file renamed
- **GIVEN** a selected file inside a folder that is also synchronised
- **WHEN** the file is seen at its new path before the folder's rename is reported
- **THEN** the file waits, and moves with its folder
