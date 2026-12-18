# cloudsync/provider-management Specification

## Purpose

Defines how users see and manage their cloud accounts: one card per account with its own health and figures, adding an account through a guided journey, renewing an expired sign-in, removing an account without losing files, and provider-neutral screens driven by what each provider can do.

## Requirements

### Requirement: Accounts are listed independently
The Providers screen SHALL list every connected account, each with its own health, insights and running operations against its limit, following the queue as it changes.
When the daemon cannot be asked, the earlier figures SHALL stay shown.
With no account connected it SHALL say so.

#### Scenario: Two accounts
- **WHEN** two accounts are connected and one needs to sign in again
- **THEN** each card shows its own health

#### Scenario: Running count
- **WHEN** an account runs three of its four allowed operations
- **THEN** its card shows three of four and follows the queue

### Requirement: Provider health
Each account SHALL show one of: healthy, syncing, warning, error, authentication required or offline.
It SHALL show syncing while the queue shows the account running and healthy once it stops, but a warning or an expired sign-in SHALL take precedence over syncing.
Every state SHALL be worded, coloured and iconed from one shared map, so it never depends on colour alone.

#### Scenario: Expired sign-in while running
- **WHEN** an account with an expired sign-in has operations running
- **THEN** its card shows authentication required, not syncing

### Requirement: Card actions follow capabilities
A card's actions SHALL be driven by the provider's capabilities.
Pause SHALL NOT be offered while the account's sign-in is expired, and pausing SHALL NOT change the shown health.
Reconnecting from a card SHALL send a connect request for the account.

#### Scenario: Expired sign-in
- **WHEN** an account needs a new sign-in
- **THEN** its card offers reconnect and not pause

### Requirement: Adding an account
Adding an account SHALL follow seven steps in order: select provider, authenticate, grant permissions, verify access, choose sync root, review configuration and activate, reusing the connect flow.
A failed sign-in SHALL keep the journey on the authenticate step with the failure shown, and a job that cannot be created SHALL keep it on the sync-root step.
Cancelling SHALL close the journey and forget the choices.

#### Scenario: Sign-in fails
- **WHEN** authentication fails during the journey
- **THEN** it stays on the authenticate step and shows the failure

### Requirement: Connecting reports the result
After connecting, the client SHALL show the account's item count, grouped and worded for the culture, and SHALL explain when the system keyring is unavailable.
While the daemon signs in, the client SHALL show it is busy.

#### Scenario: Keyring unavailable
- **WHEN** connecting fails because no keyring is available
- **THEN** the client explains it

### Requirement: Renewing an expired sign-in
While an account needs a new sign-in, the Providers screen SHALL show a warning that does not block other work, from which the user can renew the sign-in.

#### Scenario: Renew
- **WHEN** the user renews from the warning
- **THEN** a connect request is sent for that account

### Requirement: Removing an account keeps files
Removing an account SHALL require explicit confirmation, say that local and remote files are kept and how to recover, and leave the account alone if cancelled.
Disconnecting SHALL refresh the list, and a rejected disconnect SHALL show the daemon's message.

#### Scenario: Cancelled removal
- **WHEN** the user cancels removing an account
- **THEN** the account stays connected

### Requirement: Actionable provider errors
A provider error SHALL be shown with its message, error code and help link, opened through the system launcher, the correlation id from the daemon, and a link to diagnostics, never a stack trace.
An error SHALL clear once a later request works.

#### Scenario: Error with a code
- **WHEN** a provider request fails with a code
- **THEN** the code, its help link and the correlation id are shown

### Requirement: Provider-neutral screens
The provider screens SHALL NOT reference any provider implementation, and their view models and views SHALL NOT use provider-specific names.

#### Scenario: Provider name in a view
- **WHEN** a provider view names a specific provider
- **THEN** the provider UI tests fail
