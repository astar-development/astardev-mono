# Reconciliation Decision Table

> **Behaviour lives in the spec.**
> The decision table itself is specified, requirement by requirement, in [`cloudsync/reconciliation`](../../openspec/specs/cloudsync/reconciliation/spec.md).
> This document keeps the principles the table is built from.
> Where they disagree, the spec wins.

---

## Why Two Phases

Modelling every permutation of known, local and remote state directly would be unmanageable.
Reconciliation instead works in two phases:

1. Work out what changed on each side relative to the known baseline: created, deleted, renamed, modified, or a combination.
2. Resolve the pair of change sets.

Each phase is small enough to test completely, and the second phase only has to reason about intents, not raw observations.

---

## Principles Behind the Table

### Neither side changed: nothing to do

### Exactly one side changed: apply that change

The other side still matches the baseline, so there is no competing intent.

### Both sides changed different concerns: merge

```text
Rename + Content Update
```

Location and content are orthogonal, so both changes can be kept.

### Both sides changed the same concern differently: conflict

```text
Content vs Content
Rename vs Rename (to different paths)
Create vs Create (not provably the same)
```

There is no way to tell which change the user wants to keep.

### One side keeps, the other deletes: conflict

```text
Keep
vs
Delete
```

Following the delete would destroy the change the other side made, so this is competing intent, not something to resolve automatically.

### Both sides agree: nothing to do

Both deleting the item, or both renaming it to the same path, is the same intent on both sides.

---

## Architectural Summary

The reconciler is not trying to find the most likely outcome.
It is trying to find the safest correct outcome.
When uncertainty exists, a conflict is preferred over guessing.
