# Design

## Context

`Reconciler.IsSameCreation` and `BootstrapResolver.IsSame` already treat an item without a baseline as the same on both sides only when paths match and both content fingerprints are equal.
The local side records a base64 QuickXorHash; the remote side never recorded one, so the rule could never match.

## Goals / Non-Goals

**Goals:**

- Record the provider's content hash on every remote snapshot the provider reports one for.
- Let the fake provider produce the same digest as the local side, so tests and fake runs reconcile identical files.

**Non-Goals:**

- Rehashing or backfilling existing remote snapshots.
- Providers other than OneDrive and the fake provider.
- Changing the reconciliation rule.

## Decisions

- **Hash as an init property defaulting to none.** `ProviderItem.ContentHash` is an `Option<string>` init property rather than a new positional parameter, so existing callers that report no hash stay unchanged.
- **Graph sends the hash without a `$select` change.** Children and delta requests select no fields, so `file.hashes` is already in each response; the mapping reads it and ignores it for folders.
- **`QuickXorHash` moves to Domain.**
  The architecture tests forbid the fake provider from depending on the sync engine, and allow Domain and Ports.
  The hash is a pure computation over bytes that yields a Domain `ContentFingerprint`, with no I/O, so Domain fits its rules.
  Duplicating the algorithm in the fake provider was rejected: two copies could drift and the fake would stop proving the real digest matches.
- **The fake hashes what it serves.** A listed file is hashed from the bytes set for it in `Contents`, a generated file from the content `DownloadAsync` serves for it, and an upload from the bytes received.

## Risks / Trade-offs

- [Existing snapshots stay without a hash until the next delta or crawl reports the item] → acceptable: the item reconciles as before until then.
- [Domain gains a public type] → the Domain public-surface architecture test lists it explicitly.
