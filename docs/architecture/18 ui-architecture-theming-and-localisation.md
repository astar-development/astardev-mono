# 18 UI Architecture, Theming and Localisation Strategy

> **Behaviour lives in the spec.**
> The themes offered, the languages shipped, the fallback rules for missing texts and culture-aware formatting are specified in [`cloudsync/theming-and-localisation`](../../openspec/specs/cloudsync/theming-and-localisation/spec.md).
> This document keeps the reasoning behind them.
> Where they disagree, the spec wins.

## Why This Matters

Internationalisation and theming are cheap early and expensive to retrofit.
Appearance and language are presentation concerns, not business concerns, so neither the Domain nor the Sync Engine knows about them.

## Why Themes Are First-Class

Controls take every colour from the active theme and never hard-code one, so there is no dark-mode-only logic to undo.
Every theme defines the same keys, so adding a theme is adding a folder.
Purple Unicorn ships as a reminder that a new theme must never need UI changes.

## Why Meaning Never Depends on Colour

Health states combine colour, icon and text, and the trust icons are shared by every theme.
A user who cannot tell colours apart, or who picks an unusual theme, reads the same meaning.

## Why Every String Comes from Resources

Text written into views cannot be translated.
All user-visible text comes from per-feature localisation resources, so a language can be added without touching a screen.
Templates with named parameters replace string concatenation, because word order differs between languages.

## Why a Culture Service Formats Values

Dates, times, numbers and sizes are formatted in one place for the active culture, so every screen formats the same way and a language change reformats everything at once.

## Future Intent (not built)

Further languages such as en-US and it-IT, a High Contrast theme, community themes and a live theme preview are possible later; the specs list what ships today.

## Key Principle

CloudSync can take any future theme or language without changing business logic, synchronisation logic or trust-state behaviour.
