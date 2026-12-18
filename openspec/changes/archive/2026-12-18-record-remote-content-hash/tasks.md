# Tasks

## 1. Provider content hash

- [x] 1.1 Add an optional content hash to `ProviderItem`; verify existing callers compile unchanged
- [x] 1.2 Map Graph `file.hashes.quickXorHash` in the OneDrive provider for listing, delta and upload results; verify with `DriveItemMappingShould`
- [x] 1.3 Move `QuickXorHash` to Domain and fill the hash in the fake provider for listed, generated, delta and uploaded files; verify with `FakeCloudProviderShould` and the architecture tests

## 2. Remote snapshots

- [x] 2.1 Store the hash on remote snapshot observations in `ItemIndexStore`; verify with `ItemIndexStoreShould`
- [x] 2.2 Verify identical local and remote trees bootstrap in Merge, Download and Upload with no transfers and no conflicts (`IdenticalTreeBootstrapShould`), and that differing fingerprints still conflict or copy (`ReconcilerShould`, `BootstrapResolverShould`)
