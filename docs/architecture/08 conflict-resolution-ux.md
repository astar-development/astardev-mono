# 8 Conflict Resolution UX

> **Behaviour lives in the spec.**
> How a conflict is stored, announced, listed, resolved (keep local, keep remote, keep both, defer, many at once) and journaled is specified in [`cloudsync/conflict-resolution`](../../openspec/specs/cloudsync/conflict-resolution/spec.md).
> When reconciliation raises a conflict is in [`cloudsync/reconciliation`](../../openspec/specs/cloudsync/reconciliation/spec.md).
> This document keeps the reasoning behind them.
> Where they disagree, the spec wins.

---

## Why a Conflict Beats a Guess

AStarDev.CloudSync puts the user's data before convenience.
When it cannot tell which version the user meant to keep, it stops and asks rather than picking one.
A wrong guess can lose work silently; a conflict costs the user one decision.

## Why a Conflict Is Not an Error

A conflict means CloudSync found competing changes and refused to lose either.
It is an expected outcome, so it is shown calmly, in its own Conflicts screen, rather than as a failure or a blocking dialog.
Other items keep synchronising while a conflict waits.

## Why Conflicts Must Be Actionable

The user should never need to ask "why did this happen?" or "what will this button do?".
So each conflict shows what happened on each side (path, time, size, or that the side is gone) and why CloudSync stopped, and each choice says what it will do.

## Why Keep Both Is the Safe Default

Keep both is the only choice that keeps both versions: the local file survives as a dated conflict copy and the remote version takes the original name.
Keep local and keep remote replace the other side; CloudSync keeps no copy of the version they replace, though OneDrive's own version history may still hold a replaced remote file.
That is why keep both is promoted as the safest choice, in its label as well as its look, so the promotion never depends on colour.

## Why Bulk Actions Need a Confirmation

Resolving many conflicts with one choice saves time, but a mistaken bulk choice multiplies the damage.
So CloudSync never resolves a conflict by itself, and a client asks the user to confirm a choice before it sends it.

## Why Defer Exists

Some conflicts need the user to check something first, such as asking a colleague which edit is right.
Defer marks the conflict as waiting without touching the item, so it stays listed and can be resolved later.

## Why the Journal Is the Lasting Record

A resolved conflict is deleted once its work is queued, so the conflict table only ever holds conflicts that still wait for the user.
The event journal keeps what was detected, deferred and resolved, with the choice made, so the decision can still be audited.

## Success Criteria

The ideal user response is:

- I understand why AStarDev.CloudSync stopped.
- I understand my options and what each one replaces or keeps.
- I trust AStarDev.CloudSync not to lose my data without asking me.

Preserving trust is more important than minimising the number of conflicts.
