# Proposal

## Why

Remote snapshots never carry a content hash, so a file present on both sides without a baseline never counts as the same creation (design conflict C1 of `seed-sync-core`, issue #783).
Merge bootstrap turns every such file into a create-create conflict, and Download or Upload bootstrap copies it again.

## What Changes

- `ProviderItem` carries an optional content hash: none for folders and when the provider gives none.
- The OneDrive provider reads Graph `file.hashes.quickXorHash` on listing, delta and upload results.
- The fake provider reports the QuickXorHash of the content it serves and of what is uploaded to it, with the same algorithm the local side uses.
- Remote snapshot observations store the hash, so identical files reconcile to no action.
- No backfill: existing remote snapshots gain a hash when the next delta or crawl reports the item.
- The reconciliation rule itself is unchanged.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `cloudsync/cloud-provider`: listed and uploaded items carry the provider content hash when it has one.

## Impact

- `AStarDev.CloudSync.Ports` (`ProviderItem`), `AStarDev.CloudSync.OneDrive` (Graph mapping), `AStarDev.CloudSync.FakeProvider`, `AStarDev.CloudSync.Persistence` (`ItemIndexStore`).
- `QuickXorHash` moves from `AStarDev.CloudSync.SyncEngine` to `AStarDev.CloudSync.Domain`, so the fake provider can use it without depending on the sync engine.
