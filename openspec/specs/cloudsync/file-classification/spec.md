# cloudsync/file-classification Specification

## Purpose

Defines how CloudSync groups synced files by meaning: categories and terms, the shipped seed, classifying files from their extension, folders and name as they sync, suggesting new terms, tags from other programs by local path, reclassifying every file, export and import of the vocabulary, and
the Classifications screen.

## Requirements

### Requirement: Categories, terms and file links
A category SHALL group terms; a term SHALL belong to one category, be active or ignored, and record where it came from: seed, user, auto, suggested (found in file names, awaiting review) or external.
A file link SHALL join an item to a term and record whether it is automatic or the user's; links SHALL key on the item, so a rename or move keeps them and deleting the item deletes them.
Term text SHALL be compared trimmed, lower case and single spaced.

#### Scenario: Item deleted
- **WHEN** a classified item is removed from the index
- **THEN** its links are removed

#### Scenario: Same link twice
- **WHEN** the user links a file to a term it is already linked to by the user
- **THEN** no duplicate link is stored

### Requirement: Automatic links never replace the user's
Replacing a file's automatic links SHALL leave its user links in place, and a user link SHALL stay a user link when classification finds the same term.
Large link updates SHALL be written in batches.

#### Scenario: Reclassified file with a user link
- **WHEN** a file with a user link is classified again
- **THEN** the user link stays and only automatic links change

### Requirement: Shipped seed
The daemon SHALL apply the shipped categories and terms once per seed version during startup, and never in recovery mode.
Terms already stored SHALL be left as they are, so a term the user ignored or edited is never restored by a newer seed.
A seed that cannot be loaded, or names an unknown category, SHALL fail without recording its version.

#### Scenario: Newer seed after an ignore
- **WHEN** a new seed version ships a term the user had ignored
- **THEN** the term stays ignored

#### Scenario: Same version again
- **WHEN** the daemon starts with a seed version already applied
- **THEN** the seed is not applied again

### Requirement: Classifying a file
A file SHALL be linked to terms found in its extension (high confidence), its folder names (any casing) and the words of its file name, including camel-case words, matching singular and plural forms and preferring the longest phrase at each position.
A folder SHALL NOT be classified, and a file with no match SHALL stay unclassified.

#### Scenario: Extension and folder
- **WHEN** `Holidays/beach.jpg` is classified and `jpg`, `holidays` and `beach` are active terms
- **THEN** the file is linked to all three

### Requirement: Match confidence
A term whose source is suggested SHALL give only a low-confidence match, and an ignored term none.
When two signals find the same term, the file SHALL get one link, at the higher confidence.

#### Scenario: Ignored term
- **WHEN** a file name contains only an ignored term
- **THEN** the file stays unclassified

### Requirement: Classifying as files sync
Files written by a crawl or delta page SHALL be classified after the page is saved, a renamed file by its new path.
A classification failure SHALL NOT fail the sync, and a page SHALL be classified again when the vocabulary changes while it is classified.
The vocabulary SHALL be cached until any successful category or term write, and a failed write SHALL keep the cache.

#### Scenario: Vocabulary cannot load
- **WHEN** a page is saved and the vocabulary cannot be loaded
- **THEN** the page's save result is returned unchanged

### Requirement: Suggestions
A scan of every stored file path SHALL suggest words that are not yet terms in any status and not common English words, ranked by file count then alphabetically, with a hint when a word is a first name, a page at a time.
The user SHALL be able to promote a word to an active user term in a stored category, or ignore it so it is never suggested again; a blank word SHALL be refused, and parallel promotes of one word SHALL give one term.

#### Scenario: Promote
- **WHEN** the user promotes a word into a category
- **THEN** it becomes an active user term and stops being suggested

#### Scenario: Ignore
- **WHEN** the user ignores a word
- **THEN** it is kept as ignored and never suggested again

### Requirement: Tagging files from another program
`TagFilesByPath` SHALL resolve absolute local paths to synced files and report each path as tagged, not yet known or outside every scope.
It SHALL find each category by name ignoring case and each term by its compared text, adding missing ones as active external terms, and SHALL never change an existing term; an ignored term SHALL NOT be linked.
Its links SHALL be user links, so a reclassify keeps them, and it SHALL be refused in recovery mode.

#### Scenario: Existing term
- **WHEN** a program tags a file with a term the user has edited
- **THEN** the term keeps its text, source and status and the file is linked

#### Scenario: Unknown and outside paths
- **WHEN** a request names a synced file, a file not yet indexed and a path outside every scope
- **THEN** each is reported as tagged, not yet known and outside every scope

### Requirement: Untagging files from another program
`UntagFilesByPath` SHALL remove only each named file's link to the named term, keep the term for other files, add no term or category, and audit each removed link once.
Repeating it SHALL be safe; it SHALL be refused in recovery mode or when it names no file.

#### Scenario: Shared term
- **WHEN** a program untags one of two files tagged with the same term
- **THEN** only that file's link is removed and the term stays

### Requirement: Reclassify
A reclassify SHALL recompute the automatic links of every file a page at a time, report progress after each page, honour cancellation and give the same links when rerun, never touching user links.
It SHALL pause after each page so sync writes get the database between pages, and start over when the vocabulary changes during the run, up to three passes.
Only one run SHALL be active; a second start SHALL be refused.

#### Scenario: Cancelled run
- **WHEN** a reclassify is cancelled and run again
- **THEN** the files end with the same links as an uninterrupted run

#### Scenario: Second start
- **WHEN** a reclassify is started while one is running
- **THEN** the daemon answers that one is already running

### Requirement: Reclassify at startup
The last finished run SHALL be recorded with the seed version applied at the time.
After startup has finished, the daemon SHALL start a run when none was ever recorded or a newer seed was applied since; a cancelled or failed run SHALL NOT be recorded, so the next start tries again.

#### Scenario: Newer seed
- **WHEN** a newer seed was applied since the last recorded run
- **THEN** a reclassify starts once startup has finished

### Requirement: Export and import of the vocabulary
Export SHALL write one JSON file, version 1, with every category, every term with its source, status and file count, and every unreviewed suggestion, sent in parts when larger than one IPC frame.

#### Scenario: Export
- **WHEN** the user exports the vocabulary
- **THEN** the file holds every category, term and unreviewed suggestion with their file counts

### Requirement: Importing a vocabulary
Import SHALL check the whole file first and change nothing if it is invalid, then add missing categories and terms matched on name and compared text, taking the file's source and status on a clash.
It SHALL never delete, SHALL ignore counts and suggestions, and SHALL start no reclassify.
It SHALL report how many categories were added and terms added or updated, and importing the same file twice SHALL create no duplicates.

#### Scenario: Invalid file
- **WHEN** an import file is invalid
- **THEN** nothing is written and the daemon's reason is shown

#### Scenario: Clash
- **WHEN** an imported term already exists with another status
- **THEN** the file's source and status are kept and nothing is deleted

### Requirement: Classifications screen
The Classifications screen SHALL list every term with its category, source and file count a page at a time, filtered by trimmed text and ordered by the daemon by term, category or file count, reversing on a second choice.
Selecting a term SHALL list its files a page at a time with the account holding each, or say it has none; when the daemon is unreachable the terms SHALL stay with the reason.

#### Scenario: Order chosen twice
- **WHEN** the user chooses the file-count column twice
- **THEN** the daemon is asked for that order, then its reverse

### Requirement: Editing on the Classifications screen
The screen SHALL add, rename and remove categories and add, edit and remove terms, showing the daemon's reason and keeping what was typed when a change is refused; a blank or taken name, or a category that holds terms, SHALL be refused.

#### Scenario: Refused change
- **WHEN** the daemon refuses a new category name
- **THEN** its reason is shown and the typed name stays

### Requirement: Suggestions and reclassify on the Classifications screen
A Suggestions tab SHALL scan when first shown, ask for a category before promoting, and drop a promoted or ignored word from the list.
A reclassify button SHALL start a run and show its progress, also for a run started elsewhere.
Any accepted change and the end of a run SHALL read the terms again.

#### Scenario: Run ends
- **WHEN** a reclassify finishes
- **THEN** the screen reads the terms again
