# photo-manager/file-search Specification

## Purpose

Defines finding indexed files of every account by name, term, size, dates, account and type, answered from the photo manager's own index.

## Requirements

### Requirement: Search filters
Search SHALL combine every filter with AND: account, name, term text, terms, size range, date taken, modified date and photos only, which is on by default.
A name SHALL match every word in any order, ignoring case and accents and taking every character literally, and SHALL match folder names, or term text inside words, only when the user asks.

#### Scenario: Folder words
- **WHEN** the name filter matches only a folder name and folders are not ticked
- **THEN** the file is not found

#### Scenario: Photos only turned off
- **WHEN** the user turns off photos only and searches for a document's name
- **THEN** the document is found

### Requirement: Term filters
Terms SHALL match any chosen term of a category and every chosen category, through active terms only.
Each category SHALL offer its active terms with the number of files that have them.

#### Scenario: Two categories
- **WHEN** the user picks a term in each of two categories
- **THEN** only files with both terms are found

### Requirement: Size and modified date filters
The user SHALL be able to give a smallest and largest size with a unit, and a first and last modified day, both days included.
A size that is not a usable number SHALL be refused with the reason.

#### Scenario: Not a number
- **WHEN** the user types text as a size and searches
- **THEN** no search runs and the reason is shown

### Requirement: Search results
Results SHALL show each file's name, path, size, categories and account, with the total count, more read as the user scrolls.
The user SHALL be able to order them by name, size, modified date or category, in either direction.
A file that is not a photo or video SHALL show its type instead of a thumbnail, and opening it SHALL open its folder.

#### Scenario: Order by size
- **WHEN** the user orders by size, largest first
- **THEN** the largest matching file of all results is shown first
