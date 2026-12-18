# Reconciliation Algorithm

> **Behaviour lives in the spec.**
> Every reconciliation rule (change detection, the decision for each combination of local and remote change, merges, conflicts and bootstrap modes) is specified in [`cloudsync/reconciliation`](../../openspec/specs/cloudsync/reconciliation/spec.md).
> This document keeps the reasoning behind those rules.
> Where they disagree, the spec wins.

---

## Why Rename Is a First-Class Operation

Rename and move are state transitions of one item, not a delete followed by a create.

```text
Rename != Delete + Create
```

Modelling a rename as delete plus create would re-upload or re-download content that never changed, and would lose the link between the item and its history.
Identity stays stable while location changes, so the engine can move the item on the other side instead.
When detection cannot prove a rename, delete plus create is the safe fallback (see [Rename Detection Rules](04%20cloudsync-rename-detection-rules.md)).

---

## Why Ambiguity Becomes a Conflict

AStarDev.CloudSync must never silently discard user data.

```text
Ambiguity
    =
Conflict

Never
    =
Guess
```

A wrong guess can overwrite or delete the copy the user wanted to keep, and the user would not know until the data is gone.
A conflict costs the user a decision, but loses nothing.

---

## Why Known State Is Mandatory

The reconciler reasons from three inputs:

```text
Known State
    +
Current Local State
    +
Current Remote State
```

Local and remote alone cannot show intent.
If local and remote differ, either side may be the one that changed; only the last reconciled state shows which side moved away from it.
That is why an item never reconciled can only be created, and why two creations are a conflict unless their content is provably the same.

---

## Why Identity, Location and Content Are Separate

Every item has three independent aspects:

- **Identity** never changes (our item id, the provider item id).
- **Location** may change (path, parent folder, file name).
- **Content** may change independently of location (size, fingerprint, modified time, ETag).

Separating them lets a rename on one side and an edit on the other both survive: they change different aspects, so they can be merged instead of becoming a conflict.
Only competing changes to the same aspect produce a conflict.

---

## Why Reconciliation Is Pure

Reconciliation decides from the item state alone, with no I/O.
A pure decision is deterministic, can be tested exhaustively against the decision table, and can be replayed when diagnosing a sync that went wrong.
Executing the decision is the job of the operation pipeline (see [Operation Execution Pipeline](05%20operation-execution-pipeline.md)).
