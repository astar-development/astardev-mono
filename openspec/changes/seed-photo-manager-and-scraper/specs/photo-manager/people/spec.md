# Spec Delta

## Purpose

Defines how the photo manager finds faces, groups them into people, lets the user name and correct people, and sends named people to CloudSync's `People` category.
Faces never leave the machine.

## ADDED Requirements

### Requirement: Finding faces
Once its perceptual hash is done, each photo on disk SHALL have its faces found in the background, decoded upright at 1,280 pixels on its longer side: YuNet finds faces scoring at least 0.9, and SFace turns each into an embedding.
A face SHALL be kept with its box, five landmarks, score and sharpness, positions as fractions of the upright photo.
`Ai:FaceThreads` SHALL set 1 or 2 photos at once, 1 by default.

#### Scenario: Group photo
- **WHEN** a photo shows four clear faces
- **THEN** four faces are kept for it

### Requirement: Faces left out
A face smaller than 40 pixels on its shorter side, or with sharpness below 15, SHALL be left out.
A photo that could not be hashed SHALL be skipped with the same reason; a photo done by other models or settings SHALL be done again.

#### Scenario: Tiny face
- **WHEN** a face in a crowd is 25 pixels wide
- **THEN** it is not kept

### Requirement: Grouping faces into people
Once the face worker has nothing left to do, faces found since the last run SHALL be grouped in the background.
Every face of a named or ignored person, and every face the user placed, SHALL stay.
Each new or loose face SHALL join the kept person whose average face is at least 0.4 similar.

#### Scenario: New photo of a named person
- **WHEN** a new photo has a face close to a named person's average face
- **THEN** it joins that person

### Requirement: Grouping the rest
The faces left SHALL be grouped by linking each face to its 10 most similar faces of at least 0.45 similarity and letting groups settle, so a few in-between faces cannot chain two people together.
A group SHALL need at least 2 faces, and SHALL keep the id of the earlier group most of its faces were in.
The same faces SHALL always make the same groups.

#### Scenario: Two similar people
- **WHEN** two different people share one ambiguous in-between face
- **THEN** they stay two people

### Requirement: People screen
The people screen SHALL show a card for every person not ignored with at least one face, most faces first, with the clearest face and the face count.
The user SHALL name a person (a name another person already has merges the two; an empty name removes the name), merge selected people into the one with a name else the one with the most faces, and ignore selected people.

#### Scenario: Name clash
- **WHEN** the user names a person "Ann" and another person is already "Ann"
- **THEN** the two become one person named "Ann"

### Requirement: Correcting faces
Opening a card SHALL show its faces, clearest first; the user SHALL split selected faces into a new unnamed person or mark them not a person's face.
Ignored people SHALL be hidden and never tagged, their faces staying with them so they do not come back as a new group.
Faces marked not a person's SHALL never be grouped.

#### Scenario: Not a face
- **WHEN** the user marks a face as not a person's
- **THEN** it leaves the person and is never grouped again

### Requirement: People tags in CloudSync
Every `PhotoIndex:SyncInterval`, each photo with a named person's face SHALL get the name as a term of CloudSync's `People` category with `TagFilesByPath`, 200 photos per batch.
A rename, a face split off or marked not a person, or an ignored person SHALL remove the old name with `UntagFilesByPath`.
Only changes SHALL be sent; a photo CloudSync does not know yet SHALL stay pending, and when CloudSync refuses or is down the next interval SHALL try again.

#### Scenario: Rename
- **WHEN** the user renames "Ann" to "Anne"
- **THEN** CloudSync's `People` term "Ann" is removed from her photos and "Anne" is added
