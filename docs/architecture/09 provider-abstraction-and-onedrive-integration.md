# 9 Provider Abstraction and OneDrive Integration

> **Behaviour lives in the spec.**
> What a provider must offer, how it identifies items, pages results, reports uploads, and translates failures is specified in [`cloudsync/cloud-provider`](../../openspec/specs/cloudsync/cloud-provider/spec.md).
> This document keeps the reasoning behind it.
> Where they disagree, the spec wins.

---

## Why Providers Only Access, and the Engine Decides

```text
Sync Engine:  intent, state, decisions
Providers:    remote access, remote execution, translation
```

Reconciliation, conflict and rename detection, planning and state all live in the Sync Engine.
A provider only observes remote state and carries out remote actions.
If a provider made sync decisions, each new provider would need its own copy of the sync rules, and they would drift apart.

## Why Providers Expose Capabilities, Not Their API

The engine sees "list changes", "download", "upload", "rename", "delete", never Graph delta links, drive items or change tokens.
Provider-specific terms leaking into the engine would tie the engine to OneDrive and make a second provider a rewrite.

## Why the Port Lives in Ports, Not the Domain

```text
Domain  ←  Ports (ICloudProvider, ProviderError, provider models)  ←  OneDrive
                         ↑
                    Sync Engine
```

The domain holds identities, value objects and rules, and does no I/O.
The provider contract is an I/O boundary, and I/O can fail, so it belongs in Ports.
The Sync Engine and the OneDrive provider both reference Ports and never each other (enforced by the module rules in doc 11).

## Why Every Call Names Its Account

CloudSync runs several accounts at once.
Passing the account on each call, with each account keeping its own credentials, lets one provider instance serve them all without shared mutable state.

## Why a Stable Remote Identity

A provider's item id survives renames and moves, which is what lets the engine treat a remote move as a rename instead of a delete and a create (see the rename-detection spec).
Every provider the design considers (OneDrive, Google Drive, Dropbox) has such an id; the concept is the same even if the value differs.

## Why Failure Is a Small Closed Set of Values

The engine has to react differently to "try later" (rate limited, with a time), "try again" (transient), "sign in again" (authentication failed), "will never work" (permanent) and "list the scope again" (invalid delta token).
A closed set returned inside a `Result` forces every caller to handle each case, where exceptions would let one slip through unhandled.
Provider exceptions never cross the boundary, so the engine never depends on the Graph SDK.

## Why Cancellation Is Not a Failure, but a Stall Is

A cancelled call was stopped on purpose, so it propagates as cancellation and is never retried or recorded as an error.
A request that times out, or a transfer that moves no bytes for the stall timeout, was not asked to stop, so it fails as transient and retries.

## Why the Upload Returns the Stored Item

OneDrive keeps its own modified time for an uploaded file, not the local file's.
Taking the baseline from the item the provider returns means the next delta, reporting the provider's time, matches the baseline and plans nothing, while a later real change is still seen.

## Why the Engine Must Run on a Fake Provider

If the Sync Engine can run entirely against an in-memory fake provider, the boundary is in the right place.
The fake also lets tests script failures, large trees and conflicts without a real account, and without risking real data.

## Future Providers

Google Drive, Dropbox and SharePoint are candidates (see issue #364).
Adding one should mean authentication, mapping and remote operations only, with no change to the Sync Engine.
