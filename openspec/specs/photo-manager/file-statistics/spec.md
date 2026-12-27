# photo-manager/file-statistics Specification

## Purpose

Defines the counts on the photo manager's dashboard: files and their size, new files, size bands, largest files, types and categories, worked out from its own index.

## Requirements

### Requirement: File statistics
The dashboard SHALL count the indexed files and their total size, for every account or one, and for photos only when asked.
It SHALL work while CloudSync is stopped.

#### Scenario: One account
- **WHEN** the user chooses an account
- **THEN** only that account's files are counted

### Requirement: New files
The dashboard SHALL count the files first seen since local midnight today, since Monday of this week and since the first of this month, and give a count for each of the last 30 days, oldest first.

#### Scenario: Sunday
- **WHEN** today is a Sunday
- **THEN** this week starts six days back, on Monday

### Requirement: Size bands and largest files
Size bands SHALL be listed largest first, from 1 GB, 100 MB, 10 MB, 1 MB, 100 kB and 0 bytes, every band listed even when empty.
The largest files SHALL be listed biggest first with their account.

#### Scenario: Empty band
- **WHEN** no file is 1 GB or larger
- **THEN** that band is listed with zero files

### Requirement: Types and categories
Types SHALL group files by lower-case extension, most files first.
Each category SHALL count the files with an active term in it, a file counting once in each of its categories, with uncategorised files counted apart.

#### Scenario: Two categories
- **WHEN** a file has active terms in two categories
- **THEN** it counts once in each and not as uncategorised
