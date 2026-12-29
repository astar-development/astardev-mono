# Cloud provider

Defines what a cloud provider must offer CloudSync's sync engine and how it must fail: remote access per account behind one provider contract, a stable remote identity, and every provider failure translated into a small closed set of errors the engine can act on.

## Providers access, the engine decides
A provider SHALL only observe remote state and carry out remote actions: connect, reconnect and disconnect accounts, list children, look up a folder's path, read one file by id or path, list a scope page by page, read deltas,
download, upload, create folders, rename, delete and report drive information.
It SHALL make no sync decision.

### Example: Engine runs on a fake provider
- **WHEN** the sync engine runs against the in-memory fake provider
- **THEN** crawling, delta processing, planning and execution work without OneDrive

## Every call names its account
Every remote call except connecting a new account SHALL name the account it acts for, and each account SHALL keep its own credentials.

### Example: Two accounts
- **WHEN** two accounts are connected
- **THEN** each call uses the token of the account it names

## Stable remote identity
A provider SHALL give every remote item an id that stays the same when the item is renamed or moved.

### Example: Remote move
- **WHEN** an item is moved remotely
- **THEN** the provider reports it with the same id at the new path

## Paged listing and deltas resume
Listing a scope and reading deltas SHALL return pages with a resume token for the next page.
The delta token for the next round SHALL be given only with the last page.

### Example: Multi-page delta
- **WHEN** a delta spans several pages
- **THEN** each page carries a resume token and only the last carries the next delta token

## Upload returns the stored item
An upload SHALL return the item as the provider now stores it, and the engine SHALL take the baseline's size and modified time from it, so the next delta reporting the item unchanged plans nothing.

### Example: Provider keeps its own modified time
- **WHEN** a file is uploaded and the provider records a different modified time
- **THEN** the baseline holds the provider's time and the next unchanged delta plans nothing

## Folder path lookup
Looking up a folder's path SHALL read that one item, and SHALL return none for an unknown id, a file or the drive root.

### Example: Folder lookup
- **WHEN** the path of a folder is looked up
- **THEN** one request answers it

## Single file lookup
Reading one file by id or by path SHALL return the file as a listing would, and SHALL return none only when the service says nothing is there or a folder is.
A file that exists but cannot be placed in the drive SHALL be a failure, because none is taken as a delete.

### Example: File gone
- **WHEN** the service answers 404 for the file
- **THEN** the lookup returns none

### Example: Folder of the file not found
- **WHEN** the file is returned but its parent folder cannot be found
- **THEN** the call fails as transient

## Failures are a closed set of errors
A provider SHALL report every failure as one of: rate limited (with a retry-after time), transient, authentication failed, permanent, or invalid delta token, and SHALL never let a provider exception cross the boundary.

### Example: Throttled
- **WHEN** the service answers HTTP 429 with a retry-after
- **THEN** the call fails as rate limited with that time

### Example: Server error or dropped connection
- **WHEN** the service answers 5xx, 408 or 409, or the connection drops
- **THEN** the call fails as transient

### Example: Sign-in needed
- **WHEN** the service answers 401 or sign-in fails
- **THEN** the call fails as authentication failed and the account is marked as needing sign-in

### Example: Spent delta token
- **WHEN** the service answers 410 to a delta request
- **THEN** the call fails as invalid delta token

### Example: Anything else
- **WHEN** the service answers 403 or another unexpected error
- **THEN** the call fails as permanent

## Cancellation is not a failure
When the caller cancels, the provider SHALL stop and let the cancellation propagate, never turning it into an error.

### Example: Cancelled during a stalled upload
- **WHEN** the caller cancels while an upload chunk is stalled
- **THEN** the cancellation propagates instead of a transient error

## Stalled transfers fail as transient
A request that times out, or an upload chunk or download read that moves no bytes for the stall timeout (default 60 seconds), SHALL fail as transient while the caller has not cancelled.
A stall timeout that is not positive or is longer than a timer can wait SHALL stop the daemon at start.

### Example: Stalled download
- **WHEN** a download read moves no bytes for the stall timeout
- **THEN** the read fails with an I/O error and the operation retries

### Example: Invalid stall timeout
- **WHEN** the stall timeout is configured as zero
- **THEN** the daemon fails to start with a validation error

## Listed and uploaded items carry the provider content hash when it has one
A provider SHALL report, with every file it lists, reports in a delta or returns from an upload, the content hash it holds for that file, in the text it gives it (for OneDrive, the base64 `quickXorHash`).
It SHALL report no hash for a folder or when it holds none for the file.
CloudSync SHALL store the reported hash as the content fingerprint of the remote observation.

### Example: OneDrive sends a hash
- **WHEN** Graph returns a file with `file.hashes.quickXorHash`
- **THEN** the listed item carries that hash

### Example: OneDrive sends no hash
- **WHEN** Graph returns a file without `quickXorHash`, or returns a folder
- **THEN** the listed item carries no hash

### Example: Remote observation keeps the hash
- **WHEN** a listed item with a hash is indexed
- **THEN** its remote snapshot holds that hash as its fingerprint

### Example: Identical trees at bootstrap
- **GIVEN** the fake provider and the local folder hold the same files at the same paths, with no baseline
- **WHEN** the first plan runs in Merge, Download or Upload mode
- **THEN** no transfer and no conflict is queued
