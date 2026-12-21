# Spec Delta

## Purpose

Defines the photo manager's local AI: which models it downloads and how, running them on the CPU, CLIP embeddings of photos, scoring photos against CloudSync's terms, the tag review, the threshold, and keeping CloudSync's tags in step.
Photos never leave the machine; model files only come down.

## ADDED Requirements

### Requirement: Models
The photo manager SHALL use CLIP ViT-B/32's 8-bit image and text encoders with its tokenizer vocabulary and merges, YuNet and SFace, each downloaded from its official source at a pinned revision on first use.
The Settings tab SHALL list every model with its size, licence and whether it is downloaded, downloading with its percentage, or failed with why.

#### Scenario: Before first use
- **WHEN** no AI stage has run yet
- **THEN** Settings lists every model as not downloaded yet

### Requirement: Model downloads
Models SHALL be kept in `$XDG_DATA_HOME/astardev-photomanager/models`.
A download SHALL go to a `.part` file, carry on from where it stopped, and be checked against its SHA-256, a mismatch being deleted.
One download SHALL run at a time.

#### Scenario: Interrupted download
- **WHEN** a model download stops at 45% and the app restarts
- **THEN** the download carries on from 45%

#### Scenario: Corrupt download
- **WHEN** a downloaded model's SHA-256 does not match
- **THEN** it is deleted and not used

### Requirement: Running models
Models SHALL run on the CPU, each run using at most `Ai:Threads` threads, a quarter of the processors (at least 1) by default.
A stage that needs models SHALL download and load them before its first batch; while offline it SHALL fail with the reason and try again on its next run.

#### Scenario: Offline first run
- **WHEN** the face worker starts with no network and no models
- **THEN** it reports the failure and tries again later

### Requirement: CLIP embeddings
Once its perceptual hash is done, each photo on disk SHALL get a CLIP embedding in the background: shorter side shrunk to 224 pixels, centre square, normalised as CLIP was trained.
A photo that could not be hashed SHALL be skipped with the same reason; a photo embedded by another model version SHALL be embedded again.
`Ai:ClipThreads` SHALL set 1 or 2 photos at once, 1 by default.

#### Scenario: Model upgrade
- **WHEN** the embedding version changes
- **THEN** every photo is embedded again

### Requirement: Vocabulary
Photos SHALL be scored against the active terms of CloudSync's `Object`, `Colour`, `Clothing` and `Car` categories, read over IPC, and a `Scene` category of built-in scenes plus any scene terms the user added.
A term the user ignored in CloudSync SHALL be left out.
Each label SHALL be worded as a sentence about a photo for its kind, so a car make such as "escort" does not match the ordinary word.
A photo SHALL be scored again when the labels or their wording change, or its embedding changes.

#### Scenario: Ignored term
- **WHEN** the user ignores the term `beach` in CloudSync
- **THEN** photos are no longer scored against it and its tags are removed from CloudSync

### Requirement: Scoring
Every `PhotoIndex:SyncInterval`, each photo with an embedding not scored against the current vocabulary SHALL be scored: a label's confidence SHALL be its share against the other labels of its category, counted only when its similarity reaches 0.22.
The best 3 labels per category from a confidence of 0.2 up SHALL be kept in the photo index.
A run already under way SHALL be waited for rather than doubled.

#### Scenario: Nothing fits
- **WHEN** no car label reaches similarity 0.22 for a landscape photo
- **THEN** the photo gets no car tag

### Requirement: Threshold and review
A tag SHALL be accepted while its score is above zero and either the user accepted it or, unreviewed, it reaches the threshold, 0.5 by default, set in Settings between 0.2 and 0.95 and saved as it changes.
The tag review SHALL list the unreviewed tags that reach the threshold, lowest score first, 60 per page, each with its photo, term, category and score.
Accepting SHALL keep a tag whatever its score; rejecting SHALL mean it is never sent.

#### Scenario: Reject
- **WHEN** the user rejects a `red` tag already in CloudSync
- **THEN** the next run removes it from CloudSync

### Requirement: Keeping CloudSync in step
Every run SHALL send only changes, 200 photos per batch: an accepted tag CloudSync does not have yet with `TagFilesByPath`, and one no longer accepted with `UntagFilesByPath`.
The `Scene` category SHALL be created in CloudSync by the first scene tag sent.
A photo CloudSync does not know yet SHALL stay pending; when CloudSync refuses or is down, the run SHALL stop and the next interval try again.

#### Scenario: Threshold raised
- **WHEN** the user raises the threshold above a sent tag's score
- **THEN** the next run removes the tag from CloudSync
