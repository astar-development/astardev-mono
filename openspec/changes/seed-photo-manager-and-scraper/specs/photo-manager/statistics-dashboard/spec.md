# Spec Delta

## Purpose

Defines the photo manager's statistics dashboard: the figures it shows about CloudSync's files, its filters, its charts and when it refreshes.
The figures come from the daemon's `GetFileStatistics` query, specified in `cloudsync/file-statistics`.

## ADDED Requirements

### Requirement: Figures shown
The dashboard SHALL show the files first seen today, this week and this month, the file count and total size, a table of files per size band (largest band first), the 20 largest files (biggest first), files per type (most first) and files per category (most first, then the uncategorised).
Sizes SHALL be shown in decimal units (1 KB = 1,000 bytes), with one decimal place below 10 and none from 10.

#### Scenario: Size text
- **WHEN** a total is 1,500,000 bytes
- **THEN** it is shown as `1.5 MB`

### Requirement: Charts
The dashboard SHALL chart new files on each of the last 30 days (oldest first), files per size band, the 10 commonest types with every other type together, and the 10 largest categories then the uncategorised.
Charts SHALL follow the light or dark theme.

#### Scenario: Many types
- **WHEN** there are 25 file types
- **THEN** the chart shows 10 bars and one bar for the other 15 together

### Requirement: Filters
The user SHALL narrow the figures to one account, all accounts first in the list, and to image files only.
A filter change SHALL refresh the figures.

#### Scenario: One account
- **WHEN** the user picks one account
- **THEN** every figure covers only that account's files

### Requirement: Refresh
The dashboard SHALL refresh on start, every 5 minutes, on demand and on a filter change, each time over its own connection.
While CloudSync is not running it SHALL try again every 15 seconds.
An answer that arrives after a newer refresh started SHALL be dropped.
When a refresh fails, the last figures SHALL stay on screen with the reason above them.

#### Scenario: Daemon stops
- **WHEN** a refresh fails because the daemon stopped
- **THEN** the earlier figures stay and the reason shows above them

#### Scenario: Out-of-order answers
- **WHEN** the user changes the account twice quickly and the first answer arrives last
- **THEN** the figures shown are those of the second account
