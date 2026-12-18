# cloudsync/theming-and-localisation Specification

## Purpose

Defines how CloudSync looks and speaks: the themes a user can choose, the languages it ships, culture-aware formatting, and the rule that every user-visible text comes from localisation resources in every language.

## Requirements

### Requirement: Themes
The desktop client SHALL offer System followed by four CloudSync themes: Dark, Light, Hacker and Purple Unicorn.
Every theme SHALL define the same resource keys as Dark, so a new theme is only a new folder; the trust-level icons SHALL be shared outside every theme, so a theme never changes their meaning.
The saved theme SHALL be applied once the client has loaded the settings.

#### Scenario: Theme list
- **WHEN** the user opens the theme choice
- **THEN** System, Dark, Light, Hacker and Purple Unicorn are offered

#### Scenario: Missing key
- **WHEN** a theme lacks a key that Dark defines
- **THEN** the theme tests fail

### Requirement: Languages
The client SHALL ship English (United Kingdom), the default, and Spanish (Spain), discovering every language folder that has texts, and offer each language named in its own language.
Changing the language SHALL switch the texts and the formatting culture together and announce the change; choosing the same language SHALL announce nothing.
A language without texts SHALL fall back to the default language.

#### Scenario: Switch to Spanish
- **WHEN** the user chooses Spanish
- **THEN** texts and formatting switch to Spanish and open screens are reworded

#### Scenario: Language without texts
- **WHEN** a saved language has no texts
- **THEN** the default language is used

### Requirement: Every text is localised
User-visible text SHALL come from localisation resources, never from views or code.
Each feature SHALL have one resource per language with keys prefixed by the feature's name; a duplicate key, a key outside its feature or malformed resource SHALL be rejected.
A key missing in the active language SHALL fall back to the default language, then to the key itself, marked; no placeholder text SHALL appear in any resource or view.
Template parameters SHALL be filled by name, formatted for the culture.

#### Scenario: Missing translation
- **WHEN** a key exists only in English and Spanish is active
- **THEN** the English text is shown

#### Scenario: Missing everywhere
- **WHEN** no language has a key
- **THEN** the key is shown marked as missing

### Requirement: Culture-aware formatting
Dates and times SHALL be shown in local time in the active culture, with the date beside the time only when the value is not today.
Numbers SHALL use the culture's group separator; sizes SHALL use the largest binary unit with one decimal; percentages and rates SHALL have one decimal; durations SHALL be days, hours and minutes rounded to the minute; an absent value SHALL be shown as unknown; a count of one SHALL take the
singular text.

#### Scenario: Yesterday's time
- **WHEN** a time from yesterday is shown
- **THEN** its date is shown beside it

#### Scenario: Size
- **WHEN** 1,572,864 bytes are shown in English
- **THEN** the size reads 1.5 MiB
