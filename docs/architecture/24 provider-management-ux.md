# 24 Provider Management UX

> **Behaviour lives in the spec.**
> Account cards, provider health, card actions, adding an account, renewing a sign-in, removing an account and error display are specified in [`cloudsync/provider-management`](../../openspec/specs/cloudsync/provider-management/spec.md).
> This document keeps the reasoning behind them.
> Where they disagree, the spec wins.

## Purpose

A provider-agnostic experience for adding, watching and removing cloud accounts, consistent across OneDrive and any provider added later.

## UX Principles

- Trust before convenience.
- Never surprise the user.
- Visibility over automation.
- Safe defaults.
- Provider neutrality.
- Undo and recovery where possible.

## Why One Card per Account

Users with several accounts need to see each one's state on its own; one combined status would hide the account that needs them.

## Why a Provider Health Separate from Overall Health

Overall health answers "can I trust CloudSync?"; provider health answers "which account is the problem?".
An expired sign-in outranks "syncing" on a card, because it is the thing the user must act on.

## Why Capabilities Drive the Cards

Actions come from what a provider says it can do, never from its name, so a new provider needs no new screen.
The provider screens never reference a provider implementation.

## Why a Guided Journey to Add an Account

Adding an account touches sign-in, permissions and where files go; doing it in fixed steps, each of which can fail and say why, avoids half-configured accounts.

## Why Removal Keeps Files

Removing an account should never delete the user's files by surprise.
It asks for confirmation, keeps local and remote files, and explains how to reconnect; there is no local clean-up option.

## Why Errors Carry Codes and Correlation IDs

An actionable message helps the user; a code, help link and correlation id help support find the cause without a stack trace.

## Architecture Decision

The UI works only with provider abstractions, never provider implementations, so a new provider can be added without redesigning core screens.
