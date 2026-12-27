# 10 Error Handling and Recovery Strategy

> **Behaviour lives in the specs.**
> Error codes and help links, database recovery mode, expired sign-ins and local file failures are specified in [`cloudsync/error-recovery`](../../openspec/specs/cloudsync/error-recovery/spec.md).
> Retries, back-off, rate limits, dead letters and crash recovery are in [`cloudsync/operation-execution`](../../openspec/specs/cloudsync/operation-execution/spec.md).
> Translating provider failures into errors, and cancellation, are in [`cloudsync/cloud-provider`](../../openspec/specs/cloudsync/cloud-provider/spec.md).
> A spent delta token is in [`cloudsync/crawl-and-delta`](../../openspec/specs/cloudsync/crawl-and-delta/spec.md), and conflicts in [`cloudsync/conflict-resolution`](../../openspec/specs/cloudsync/conflict-resolution/spec.md).
> This document keeps the reasoning behind them.
> Where they disagree, the specs win.

---

## Why Errors Are Expected

Network drops, throttling, locked or denied files, full disks, crashes and spent delta tokens are normal for a sync client.
CloudSync is built to detect a failure, recover where it can, and carry on, rather than stop.

## Why One Item Must Not Stop the Rest

A failure on one item must not stop the remaining operations, scopes or sync jobs.
A file that cannot be synchronised is dead-lettered and stays visible; everything else continues.

## Why Failure Is a Value

Failures that can be expected are returned as `Result` or `Option` values from `AStarDev.FunctionalParadigm`, not thrown, so each caller must decide what a failure means.
Code that calls a throwing API wraps the call (`Try.Run` / `Try.RunAsync`) and maps the exception to an error value.
Exceptions remain for programmer errors and framework contracts, such as a hosted service that must stop the host from starting; a few places still catch exceptions directly.

## Why Cancellation Is Not a Failure

A cancelled request is the caller changing its mind, not something going wrong.
So cancellation propagates as `OperationCanceledException` and is never turned into an error value or retried.

## Why Every Error Has a Code

A short, stable code (`CS-<MODULE>-<NNNN>`) and a help link let a user search for an error and let support match a report to its cause without reading a stack trace.

## Why Only Some Failures Retry

Retrying only helps when a later attempt can succeed.
A dropped connection or a timeout is retried with back-off; a refused permission, an unsupported path or a file that cannot be opened is dead-lettered at once, because repeating it changes nothing.
On Linux, file locks are advisory, so a file that cannot be opened is treated as permanent rather than waited on.
A file that has gone by the time its operation runs is dead-lettered too; the next scan sees it gone and plans again, so the state still converges.

## Why an Expired Sign-In Is Shown, Not Hidden

When the provider refuses an account's stored sign-in, the account is marked as needing a new sign-in, and clients show "Sign in again".
CloudSync does not pause the account's queue: operations that fail because of the expired sign-in are dead-lettered like any other permanent failure, and nothing resumes them automatically.
The user signs in again and retries the dead letters.

## Why a Corrupt Database Stops Synchronisation

Synchronising from a database that cannot be trusted could delete or overwrite the wrong files.
So a failed integrity check at startup puts the daemon into recovery mode: no sync work starts, the file is left untouched for diagnosis, and the daemon still answers status so the user can see what is wrong.
Only database corruption is detected this way; there is no per-item quarantine.

The full check reads the whole file many times over, which can take minutes on a large database.
So it runs only after a stop that was not clean, or when no check has passed in the last 7 days.
The accepted cost is that damage after a clean stop, such as a disk fault, can go unnoticed for up to 7 days.

## Why Users See Errors

CloudSync explains errors rather than hiding them.
Users should see what failed, why, what CloudSync is doing about it and whether they need to act, without unhandled exceptions or raw stack traces in normal use.

## Architectural Summary

CloudSync is designed to survive process crashes, provider failures, network loss, spent tokens, locked files and user mistakes.
The objective is not to prevent every failure; it is to detect, recover, continue and preserve user data.
