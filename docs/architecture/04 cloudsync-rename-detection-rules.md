# Rename Detection Rules

> **Behaviour lives in the spec.**
> When CloudSync treats a path change as a rename, and what evidence it needs, is specified in [`cloudsync/rename-detection`](../../openspec/specs/cloudsync/rename-detection/spec.md).
> This document keeps the reasoning behind those rules.
> Where they disagree, the spec wins.

---

## Why a Missed Rename Beats a False One

The engine prefers a false negative over a false positive:

```text
False Negative Rename   (acceptable)
False Positive Rename   (never)
```

A false positive pairs two unrelated files, so the engine moves one file over another and attaches the wrong history to it.
That corrupts state tracking and can lose content.
A false negative only costs efficiency: the file is deleted and created again, and its content is transferred once more.
Every rule below follows from this.

---

## Why Identity Is Stronger Than Path

A path change does not imply a new item.
When the stable identity of an item is unchanged, the item has been renamed, even if every path segment changed.
Moves and renames are the same operation: in both cases the path changed and the identity did not.

### Remote: the provider item id is enough

The provider's item id is authoritative and never reused, so a known id at a new path needs no further evidence.

### Local: filesystem identity needs the size too

A filesystem identity (such as device and inode) survives a rename on the same volume.
But the filesystem can reuse an identity once a file is deleted, so an equal identity alone could pair a deleted file with an unrelated new one.
Requiring the same size as well rejects that reuse cheaply.

---

## Why Content Matching Is Restricted

When filesystem identity is missing (for example, after a copy between volumes), content is the only evidence left.
A content match needs an equal fingerprint, size and modified time, because a fingerprint alone can match two genuine copies of the same file.
Two files whose identities are both known and different are different files, whatever their content, so content never overrides identity.

---

## Why Only Unique Pairings Count

If one missing file matches two new files, or one new file matches two missing files, there is no way to know which pairing is real.
Guessing would risk a false positive, so an ambiguous match is left as delete plus create.

---

## Why Timing Is Not Evidence

A delete followed closely by a create is common for unrelated files (save-as, editor temp files, build output).
Timing is therefore never used to prove a rename.
