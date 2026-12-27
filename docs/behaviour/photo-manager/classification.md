# Classification

Defines how the photo and file manager groups files by meaning: categories and terms, the shipped seed, classifying files from their extension, folders and name, suggestions, reclassifying, export and import, the Classifications screen, and the one-time copy of CloudSync's terms and tags.

## Categories, terms and file tags
A category SHALL group terms; a term SHALL belong to one category, be active or ignored, and record its source: seed, user, auto, suggested or external.
A tag SHALL join a file to a term and record whether it is automatic or the user's; a rename or move SHALL keep it, and removing the file from the index SHALL delete it.
Term text SHALL be compared trimmed, lower case and single spaced.

### Example: File renamed
- **WHEN** a tagged file is renamed
- **THEN** its user tags stay

### Example: Same tag twice
- **WHEN** a file is tagged with a term it already has
- **THEN** no duplicate tag is stored

## Automatic tags never replace the user's
Replacing a file's automatic tags SHALL leave its user tags in place, and a user tag SHALL stay a user tag when classification finds the same term.

### Example: Reclassified file with a user tag
- **WHEN** a file with a user tag is classified again
- **THEN** the user tag stays and only automatic tags change

## Shipped seed
The photo and file manager SHALL apply the shipped categories and terms once per seed version, after the copy from CloudSync has finished.
Terms already stored SHALL be left as they are.
A seed that cannot be loaded, or names an unknown category, SHALL fail without recording its version.

### Example: Newer seed after an ignore
- **WHEN** a new seed version ships a term the user had ignored
- **THEN** the term stays ignored

## Classifying a file
A file SHALL be tagged with terms found in its extension (high confidence), its folder names and the words of its file name, including camel-case words, matching singular and plural forms and preferring the longest phrase at each position.
A file with no match SHALL stay unclassified.

### Example: Extension and folder
- **WHEN** `Holidays/beach.jpg` is classified and `jpg`, `holidays` and `beach` are active terms
- **THEN** the file is tagged with all three

## Match confidence
A suggested term SHALL give only a low-confidence match, and an ignored term none.
When two signals find the same term, the file SHALL get one tag, at the higher confidence.

### Example: Ignored term
- **WHEN** a file name contains only an ignored term
- **THEN** the file stays unclassified

## Classifying as files are indexed
New and renamed files SHALL be classified after their page of the listing is saved.
A classification failure SHALL NOT fail the index run, and the file SHALL be tried again on the next run.

### Example: Vocabulary cannot load
- **WHEN** a page is saved and the vocabulary cannot be loaded
- **THEN** the page stays saved and its files are classified on a later run

## Reclassify
A reclassify SHALL recompute the automatic tags of every file in batches, report progress, honour cancellation and give the same tags when rerun, never touching user tags.
It SHALL start over when the vocabulary changes during the run, up to three passes, and only one run SHALL be active.

### Example: Cancelled run
- **WHEN** a reclassify is cancelled and run again
- **THEN** the files end with the same tags as an uninterrupted run

### Example: Second start
- **WHEN** a reclassify is started while one is running
- **THEN** it is refused, saying one is already running

## Reclassify at startup
The photo and file manager SHALL start a reclassify when none was ever finished or a newer seed was applied since the last finished one.
A cancelled or failed run SHALL NOT count as finished.

### Example: Newer seed
- **WHEN** a newer seed was applied since the last finished run
- **THEN** a reclassify starts

## Suggestions
A scan of every indexed path SHALL suggest words that are not yet terms in any status and not common English words, ranked by file count then alphabetically, with a hint when a word is a first name.
The user SHALL be able to promote a word to an active term in a category, or ignore it so it is never suggested again.

### Example: Promote
- **WHEN** the user promotes a word into a category
- **THEN** it becomes an active user term and stops being suggested

### Example: Ignore
- **WHEN** the user ignores a word
- **THEN** it is kept as ignored and never suggested again

## Export of the vocabulary
Export SHALL write one JSON file, version 1, with every category, every term with its source, status and file count, and every unreviewed suggestion.
A file CloudSync exported SHALL import unchanged.

### Example: Export
- **WHEN** the user exports the vocabulary
- **THEN** the file holds every category, term and unreviewed suggestion with their file counts

## Importing a vocabulary
Import SHALL check the whole file first and change nothing if it is invalid, then add missing categories and terms, taking the file's source and status on a clash.
It SHALL never delete, SHALL start no reclassify, and SHALL report what it added and updated.

### Example: Invalid file
- **WHEN** an import file is invalid
- **THEN** nothing is written and the reason is shown

### Example: Same file twice
- **WHEN** the same file is imported twice
- **THEN** no duplicate category or term is stored

## Classifications screen
The photo and file manager SHALL have a Classifications screen that lists every term with its category, source and file count a page at a time, filtered by text and ordered by term, category or file count, reversing on a second choice.
Selecting a term SHALL list its files with the account holding each, or say it has none.

### Example: Order chosen twice
- **WHEN** the user chooses the file-count column twice
- **THEN** the order is reversed

## Editing on the Classifications screen
The screen SHALL add, rename and remove categories and add, edit, ignore and remove terms.
A blank or taken name, or removing a category that holds terms, SHALL be refused with the reason, keeping what was typed.

### Example: Refused change
- **WHEN** the user adds a category whose name is taken
- **THEN** the reason is shown and the typed name stays

## Copying CloudSync's terms and tags
On first use the photo and file manager SHALL copy every category, every term with its identity, source and status, and every user tag from CloudSync, then never copy them again.
The copy SHALL carry on where it stopped after an interruption, and no seed or classification SHALL run before it has finished.
Starting or restarting it SHALL never delete a category, term or tag the user made in the photo and file manager.
A term the user made with the same category and text as one of CloudSync's SHALL become one term with it, with CloudSync's identity, source and status, and SHALL keep its tags.
It SHALL be reported as complete only when every term and every user tag CloudSync holds is found stored.
When it finishes, the photo and file manager SHALL show how many terms and tags CloudSync sent and how many it stored.

### Example: Interrupted
- **WHEN** the photo and file manager stops halfway through the copy
- **THEN** the next start continues it and stores each tag once

### Example: CloudSync stopped
- **WHEN** CloudSync cannot be reached
- **THEN** the copy waits and is tried again, and nothing is recorded as copied

### Example: Album rule on a term
- **WHEN** an album rule names a CloudSync term
- **THEN** the rule still finds the same files after the copy

### Example: Own tag before the copy
- **WHEN** a file has a tag the user made in the photo and file manager, and the copy starts, or starts over after it was incomplete
- **THEN** the tag is still there, next to those from CloudSync

### Example: Counts differ
- **WHEN** fewer tags were stored than CloudSync sent
- **THEN** the difference is shown with its reason and the copy is not reported as complete

## CloudSync without classification
CloudSync keeps its old terms and tags until the user deletes them by hand; the CloudSync observability runbook says how to check the copy first.
When CloudSync answers that it holds no classifications, the photo and file manager SHALL record the copy as not needed, say so, and start from the shipped seed.
Terms and tags that an interrupted copy had already stored SHALL be kept, and the photo and file manager SHALL say that the copy was stopped, with its counts.

### Example: New machine
- **WHEN** the photo and file manager first starts beside a CloudSync that only syncs
- **THEN** the shipped seed is applied and every file is classified

### Example: Old tables deleted after the copy
- **WHEN** the user deletes CloudSync's old tables once the copy is complete
- **THEN** every term and tag in the photo and file manager stays, and nothing is copied again
