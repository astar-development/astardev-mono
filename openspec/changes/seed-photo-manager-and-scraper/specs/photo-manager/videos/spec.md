# Spec Delta

## Purpose

Defines how the photo manager handles video files among CloudSync's image files: reading their details with ffprobe and showing a frame as their thumbnail.

## ADDED Requirements

### Requirement: Videos are told apart
A file SHALL be a video by its extension; videos SHALL skip every photo processing stage.

#### Scenario: MP4 in the index
- **WHEN** the index lists `holiday.mp4`
- **THEN** no photo metadata, hash, face or CLIP stage processes it

### Requirement: Video details
Each video on disk SHALL have its duration, size, codec and recording time read in the background with `ffprobe`, run with an argument list, never a shell.
The recording time, when the video has one, SHALL be its date taken, read from the video rather than estimated.
`PhotoIndex:VideoThreads` SHALL set how many videos are read at once.
Without `ffprobe` the worker SHALL stop with how to install ffmpeg on Fedora and Linux Mint, shown once in its status, and try again at its next run.

#### Scenario: No ffprobe
- **WHEN** ffprobe is not installed
- **THEN** the video worker's status says to install ffmpeg and no video is marked failed

### Requirement: Video thumbnails
A video's thumbnail SHALL be a frame grabbed with `ffmpeg` one second in, past any fade from black, else the first frame of a shorter clip.

#### Scenario: Short clip
- **WHEN** a clip lasts half a second
- **THEN** its first frame is the thumbnail
