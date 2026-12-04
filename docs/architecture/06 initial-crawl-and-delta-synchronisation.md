# 6 Initial Crawl and Delta Synchronisation

## Architectural Principles

### Selective Sync Is A Core Feature

AStarDev.CloudSync does not assume an entire OneDrive should be synchronised.

Users may select:

- Individual folders
- Nested folders
- Multiple independent folders
- Individual files at the drive root

Example:

```text
OneDrive
├── Photos                ✗
├── Videos                ✗
├── Documents             ✓
│   ├── Clients           ✓
│   └── Archive           ✗
└── Notes                 ✓
```

Only selected content becomes part of the sync scope.

An unchecked child of a selected folder is stored as an exclusion, so its subtree is left alone while the rest of the parent continues to sync. If scopes overlap, the most-specific path wins; a more-specific include can re-enable content inside an exclusion. Excluding or removing a scope does not delete already-synced local files.

Pending sync operations within an excluded or removed subtree are discarded, so work queued before the selection change does not continue afterward.

---

### Nothing Is Synced By Default

When a new account is connected:

```text
Connected
    !=
Synchronising
```

The initial state is:

```text
Account Connected
No Sync Scope Defined
```

Users explicitly choose what should be synchronised.

---

### Sync Scope Is A First-Class Concept

A Sync Job may contain one or more Sync Scopes.

```text
Sync Job
    ├── Documents
    ├── Notes
    └── Projects
```

The engine only indexes and synchronises selected scopes.

---

### Delta Synchronisation Is The Normal Operating Mode

Full crawls are exceptional.

Normal operation is:

```text
Delta Token
    ↓
Changed Items
    ↓
Reconciliation
```

The objective is to move into delta mode as quickly as possible.

---

### Initial Crawl Must Be Resumable

A crawl of hundreds of thousands of files may take significant time.

AStarDev.CloudSync must persist progress continuously.

A restart should resume from the last checkpoint.

Never:

```text
Restart
    ↓
Start Again From Zero
```

---

## Sync Scope Discovery

After account connection:

```text
Authenticate
    ↓
Enumerate OneDrive Hierarchy
    ↓
Present Tree To User
    ↓
Select Sync Scopes
    ↓
Create Sync Job
```

Only after scope selection does indexing begin.

---

## Bootstrap Modes

When a scope is selected the user chooses an initialisation strategy.

### Download From OneDrive

```text
OneDrive
    ↓
Local
```

Remote content is considered authoritative.

---

### Upload To OneDrive

```text
Local
    ↓
OneDrive
```

Local content is considered authoritative.

---

### Merge Existing Content

```text
Local
    ↔
OneDrive
```

Existing content on both sides is analysed using normal reconciliation rules.

No content is discarded without an explicit user decision.

---

## Initial Crawl Pipeline

```text
Selected Scope
        ↓
Enumerate Remote Items
        ↓
Persist Item Metadata
        ↓
Persist Snapshots
        ↓
Persist Crawl Checkpoint
        ↓
Continue
```

Metadata is stored incrementally.

Large crawls must not accumulate state purely in memory.

---

## Incremental Availability

AStarDev.CloudSync becomes usable before crawl completion.

Example:

```text
Items Indexed
143,821 / 702,144

Status
Synchronising
```

The application remains operational while indexing continues.

---

## Metadata First Strategy

For MVP:

```text
Metadata
    YES

Files On-Demand
    FUTURE
```

The crawl records:

- Item identity
- Path
- Size
- Modified time
- ETag
- Parent relationship

The system does not require a complete content download before becoming operational.

---

## Provider State

Provider state is persisted continuously.

Example:

```text
Delta Token
Last Successful Delta
Last Crawl Checkpoint
Last Crawl Time
```

This state enables efficient recovery and resumption.

---

## Delta Token Lifecycle

### Initial Crawl

```text
Enumerate Scope
    ↓
Reach Delta Boundary
    ↓
Store Delta Token
```

---

### Normal Operation

```text
Stored Delta Token
    ↓
Request Deltas
    ↓
Apply Changes
    ↓
Store New Delta Token
```

---

Planning follows each round of delta processing, but a job whose last plan succeeded is planned again only after a write that can change the plan: anything this process commits to the state database except a delta page without changes, which only moves bookmarks. The first round after a job starts, and every round after a failed plan, plans. The removed folder cleanup below runs every round.

### Remote Deletes

A delta delete covers the reported item and every item linked below it by its provider-reported parent, never by path.

```text
Item Reported Deleted
    ↓
File With A Local Snapshot On Disk?
    ├─ Yes → Keep As Local-Only Item
    │        (no remote id, no parent link, no Remote snapshot,
    │         Local snapshot kept)
    └─ No  → Remove Item And Snapshots
```

Baselines are untouched. Planning follows delta processing directly, and a remote delete raises no local event, so the kept `Local` snapshot is what lets the planner decide without a rescan: an unchanged file is deleted locally (`DeleteLocal`), a changed file raises a KeepDelete conflict. Dropping the row instead would make the item look gone on both sides, forget its baseline and later upload the file again.

The path of every removed folder row, the deleted folder and its id-linked subfolders, is recorded in the same transaction that removes the rows, so the record survives a restart. Once the planned work under a recorded folder has finished, the local folder is removed if it is empty (doc 05). Folders emptied by local actions or by file-only deletes are left alone.

A file on disk that was never synchronised has no baseline, so it is treated as a new local file and uploaded; it is never deleted.

The `Local` snapshot can be older than the disk, so a local delete checks the file itself before removing it (doc 05).

---

### Token Failure

If a delta token becomes invalid:

```text
Invalidate Token
    ↓
Scoped Reindex
    ↓
Acquire New Token
    ↓
Resume Delta Mode
```

A token failure must never require a complete application reset.

---

## Recovery Rules

### Daemon Restart

```text
Load Provider State
    ↓
Resume Crawl Or Delta Processing
```

---

### Partial Crawl Failure

```text
Load Last Checkpoint
    ↓
Continue Enumeration
```

---

### Network Failure

```text
Pause Processing
    ↓
Retry
    ↓
Resume
```

No special reconciliation logic is required.

---

## Future Capability: Files On-Demand

Files On-Demand is explicitly considered a post-MVP capability.

Future implementations may introduce:

```text
Online Only
Cached
Always Available
```

materialisation states.

The MVP architecture must not prevent this capability from being added later.

---

## Summary

The objective of the initial crawl is not to synchronise content.

The objective is to establish authoritative knowledge of the selected sync scope and transition into efficient delta-based synchronisation.

For large OneDrive accounts:

```text
Initial Crawl
    ↓
Checkpointed Inventory
    ↓
Delta Mode Forever
```

is the desired operational model.

---

# Remote Folder Rename and Move

A delta reports a renamed or moved folder alone, without its descendants.

Applying the delta, in one transaction:

- rewrites the paths of the folder, of every item linked below it by parent id, and of their baselines;
- rewrites the paths of selected and excluded folders at or below it;
- records the local move still owed.

Before planning, the local folder is moved once. Rows recorded on disk under the old folder, such as local-only files, follow it.

While a move is owed:

- no operation of the job is claimed, and the job is not planned;
- local scans ignore both the old and the new folder.

The move waits for running operations to end. It never deletes, replaces or merges. A refused move (occupied target, symbolic link, access denied) is logged and retried every round.
