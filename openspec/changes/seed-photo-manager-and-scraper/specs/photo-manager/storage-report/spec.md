# Spec Delta

## Purpose

Defines the photo manager's storage report: per account, the storage used and allowed beside the space removing duplicates and clutter would save.
Nothing is deleted.

## ADDED Requirements

### Requirement: Savings per account
For each account, the report SHALL work out the space that removing duplicates and clutter would save, from the duplicate sets with their keepers and the clean-up candidates already found.
Every photo of a set but its keeper SHALL count; one whose keeper is in another account SHALL count apart and not in the account's total.
A file SHALL count once, under the first reason that applies, in order: exact copy, similar photo, burst shot, screenshot, blurry or badly exposed, large video.

#### Scenario: Copy and screenshot
- **WHEN** a screenshot is also an exact copy of its set's keeper
- **THEN** it counts once, as an exact copy

#### Scenario: Keeper elsewhere
- **WHEN** a copy's keeper is in another account
- **THEN** it counts apart from the account's total

### Requirement: Report
The report SHALL list the accounts by name, then an all-accounts total, each with storage used and allowed from CloudSync's `GetProviders`, the savings as figures, and a bar stacked by reason scaled so the account that could save most fills it.
It SHALL be read again each time its tab is shown.
Opening a reason SHALL show the duplicate or clean-up review on that kind.

#### Scenario: Unknown storage
- **WHEN** CloudSync does not know an account's quota
- **THEN** the account's savings still show and its storage is blank

### Requirement: CSV export
The report SHALL save as CSV: one line per account and the total, sizes in bytes, unknown storage left empty.

#### Scenario: Save
- **WHEN** the user saves the report
- **THEN** each account and the total is one CSV line with sizes in bytes
