# Spec Delta

## Purpose

Defines the tag flag editor of the Wallhaven scraper: how the owner sees and changes the ignore, is name and famous flags of every tag the scrapes stored.

## ADDED Requirements

### Requirement: Listing tags
The editor SHALL list every stored tag by name with its Wallhaven category and its ignore, is name and famous flags.
A filter SHALL show only the tags whose names contain its text, ignoring case; an empty filter SHALL show every tag.
Showing the Tags page SHALL reload the list, so it includes tags stored by scrapes since and drops unsaved edits.

#### Scenario: Filter
- **WHEN** the user types `doe`
- **THEN** only tags whose names contain "doe" in any case are shown

### Requirement: Saving flags
Save SHALL write only the tags whose flags changed since they were loaded or last saved, so tags a scrape stored meanwhile are not overwritten.
The status SHALL say how many tags were saved, or why loading or saving failed.
Each tag's name and category SHALL not be editable.

#### Scenario: Nothing changed
- **WHEN** the user saves without changing a flag
- **THEN** nothing is written and the status says 0 tags were saved

#### Scenario: Ignore a tag
- **WHEN** the user flags a tag ignore and saves
- **THEN** later scrapes do not download wallpapers carrying it
