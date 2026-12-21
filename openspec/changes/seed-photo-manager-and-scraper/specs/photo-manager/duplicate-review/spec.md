# Spec Delta

## Purpose

Defines the photo manager's duplicate review: finding exact copies, similar photos and bursts across every account, suggesting which photo to keep, remembering the user's decisions, and exporting a removal list.
Nothing is ever moved or deleted.

## ADDED Requirements

### Requirement: Exact duplicates
A set of exact duplicates SHALL be photos with the same size and local hash at two or more absolute paths, across every account.
One absolute path SHALL count once, so a file reached through two sync jobs is one copy.
Empty files and photos not on disk SHALL be left out.
The screen SHALL say how many photos are not hashed yet, so are in no set.

#### Scenario: Same file in two jobs
- **WHEN** one file on disk is reached through two sync jobs
- **THEN** it is not a set of duplicates

### Requirement: Similar photos
Photos SHALL be similar when their pHashes differ in at most the similarity threshold, 8 bits by default.
The thresholds SHALL be read from the photo index's settings, with the defaults when none are saved; no screen edits them yet.
Pairs SHALL be merged into sets; exact copies of one photo SHALL count as one photo, so exact duplicates are never a similar set.

#### Scenario: Resized copy
- **WHEN** a photo and a resized copy of it have pHashes 5 bits apart
- **THEN** they form a set of similar photos

### Requirement: Bursts
Shots SHALL be a burst when they come from the same camera make and model, both recorded, with dates read from the photos (not estimated) at most the burst seconds apart (3 by default) and pHashes within the burst threshold (16 bits by default).
A photo without a camera make or model SHALL never be part of a burst; a pair that is a burst SHALL be a burst only, not also similar.

#### Scenario: Burst
- **WHEN** three shots from one camera are taken within two seconds with close pHashes
- **THEN** they form one burst set and not a similar set

#### Scenario: Unknown camera
- **WHEN** two shots with close pHashes record no camera
- **THEN** they can be similar but never a burst

### Requirement: Refreshing pairs
Similar and burst pairs SHALL be refreshed in the background once hashing is idle, for the photos whose hash or metadata changed.
Saving different thresholds SHALL pair every photo again.

#### Scenario: New photos indexed
- **WHEN** new photos are hashed and the hash worker goes idle
- **THEN** only the sets touching those photos are worked out again

### Requirement: Keeper rules
Each set SHALL suggest one photo to keep and why; the rules apply in order, each breaking only the ties of those before it.
The rules SHALL be: highest resolution; records its original date; largest file; not in a Downloads, WhatsApp, Wallpapers, Screenshots, Telegram or Messenger folder (any folder of its path, ignoring case); earliest taken; shortest path; first path in ordinal order.
For a burst the sharpest shot SHALL win first.

#### Scenario: Downloads copy
- **WHEN** two copies tie on resolution, date and size and one is under `Downloads`
- **THEN** the other is kept, for not being in a downloads folder

### Requirement: Reviewing sets
The review SHALL show one kind at a time (exact copies first), narrowed to an account and to a folder containing some text, most wasted space first, 20 sets per page as the list scrolls.
Each set SHALL show its photos side by side with dimensions, size, date taken, path and account, the keeper and why.
Totals SHALL give the sets, the photos that could go and the space they waste, leaving out sets marked not duplicates.

#### Scenario: Account filter
- **WHEN** the user picks one account
- **THEN** only sets with a photo in that account are listed

### Requirement: Decisions
The user SHALL keep another photo of a set, or mark the set not duplicates; both SHALL be kept in the photo index and outlive paging and refreshes.
A set marked not duplicates SHALL leave the totals at once and stay in view, marked, until the next refresh; an option SHALL list such sets so the mark can be undone.

#### Scenario: Mark not duplicates
- **WHEN** the user marks a set not duplicates
- **THEN** the totals drop at once and the set stays in view, marked

### Requirement: Set identity
A set SHALL be known by its content: an exact set by its size and hash, which another copy joining leaves alone.
A similar or burst set SHALL be known by a hash of its members, so a set that gains or loses a photo is reviewed afresh.

#### Scenario: Copy joins an exact set
- **WHEN** a third copy joins an exact set whose keeper the user chose
- **THEN** the user's keeper stays chosen

### Requirement: Removal list
The removal list SHALL name every photo but the keeper of each set of every kind, ignoring the screen's filters and leaving out sets marked not duplicates.
A photo any set keeps SHALL never be listed, and a photo in more than one set SHALL be listed once.

#### Scenario: Keeper in another set
- **WHEN** a photo is the keeper of one set and a copy in another
- **THEN** it is not on the list

### Requirement: Saving the removal list
The screen SHALL show how many photos and bytes the list names before asking where to save it, as CSV (RFC 4180) or JSON by the file's extension.
Cancelling the dialog SHALL save nothing and keep the list ready.
The CSV SHALL have the columns `Path,Account,Size,SetType,KeeperPath,Reason`.

#### Scenario: JSON file
- **WHEN** the user saves the list as `removals.JSON`
- **THEN** it is written as JSON
