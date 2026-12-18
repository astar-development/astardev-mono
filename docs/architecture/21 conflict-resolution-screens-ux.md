# 21 Conflict Resolution UX

> **Behaviour lives in the spec.**
> What the conflict screens must guarantee (listing waiting conflicts, the four choices, confirmation before sending, keep both promoted without relying on colour) is specified in [`cloudsync/conflict-resolution`](../../openspec/specs/cloudsync/conflict-resolution/spec.md).
> The reasoning is in document 08.
> This document keeps the intent of the screens.
> Where they disagree, the spec wins.

## Purpose

Describes how CloudSync presents and explains conflicts so the user can decide with confidence.

## Core Principle

When CloudSync cannot safely decide, it asks the user rather than risking silent data loss.

## User Trust Goals

Users understand what happened, why CloudSync detected a conflict, which versions exist, and what each choice will keep or replace.

## Dashboard Integration

Conflicts appear in the Attention Required section of the dashboard and count towards the overall trust status.

## Conflict List

A list of the conflicts that wait for the user, oldest first, with the affected item, how long it has waited and whether it was deferred.

## Conflict Detail

The local and remote sides of the focused conflict, side by side where practical: path, modified time and size, or a note that the side no longer exists, with a sentence on why the conflict was raised.

## Choices

Keep local, keep remote, keep both and defer, for the focused conflict or every ticked one.
Keep both is the only choice that keeps both versions; keep local and keep remote replace the other side.
Each choice is confirmed before it is sent.
Options such as rename both or manual review are not built.

## Notifications

A conflict notification explains its impact and links straight to the conflict.

## Accessibility and Localisation

Conflict status and meaning never depend on colour alone.
All conflict text is localised.

## Illustrative Conflict Flow

Conflict Detected → Explain Conflict → Present Choices → User Decision → Confirmation → Audit Recorded
