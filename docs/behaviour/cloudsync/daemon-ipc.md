# Daemon IPC

Defines how CloudSync's daemon and its UI clients talk: a local, owner-only socket carrying commands, queries and events in size-limited frames, a startup gate, failure replies with error codes, and clients that survive the daemon going away.

## Local owner-only transport
The daemon SHALL serve IPC on a Unix domain socket on the local machine only.
The socket and any directory created for it SHALL be accessible to their owner only, and the socket file SHALL be removed when the server stops.

### Example: Socket permissions
- **WHEN** the daemon starts its IPC server
- **THEN** the socket is readable and writable by its owner only

### Example: Unusable socket path
- **WHEN** the socket path cannot be used
- **THEN** the server fails to start with an error

## Commands, queries and events
Commands SHALL request a change and be answered accepted, rejected (with a message fit for display) or validation error.
Queries SHALL read state without changing it.
Events SHALL be pushed by the daemon to subscribed clients only.

### Example: Rejected command
- **WHEN** the daemon cannot carry out a command
- **THEN** the answer is rejected with a message fit for display

### Example: Subscriber receives events
- **WHEN** a client subscribes and the daemon publishes an event
- **THEN** the client receives it

## Clients see projections, not domain models
IPC messages SHALL carry view models made for clients, never the daemon's domain or persistence types.

### Example: Query result
- **WHEN** a client queries sync jobs
- **THEN** it receives job views, not stored entities

## Frames are size-limited and validated
Every message SHALL travel in one frame of at most 1 MiB.
A frame that is too large, negative in length, cut short or not a valid envelope SHALL be reported as a failure, and the server SHALL keep serving other requests and clients.

### Example: Oversize frame
- **WHEN** a peer sends a frame over 1 MiB
- **THEN** the frame is refused as a failure

### Example: Malformed frame
- **WHEN** a peer sends a malformed frame
- **THEN** the failure is reported and the server keeps serving

### Example: Response too large
- **WHEN** a reply would exceed the frame limit
- **THEN** the client gets a failure reply instead

## Failure replies carry an error code
A request the daemon cannot answer SHALL get an error reply with the request id, a message fit for display and a code of the form `CS-IPC-NNNN` with a help link.
A client SHALL surface it as a handler failure, dropping a code it cannot read but still reporting the failure.

### Example: Unreadable code
- **WHEN** a failure reply carries a code the client cannot read
- **THEN** the client reports the failure without a code

## Startup gate
While the daemon is starting, IPC SHALL answer only daemon-status queries, reporting each startup step and the account or job it works on; every other request SHALL fail.
Once every handler is ready, the daemon SHALL report running.

### Example: Request during startup
- **WHEN** a client sends a command while the daemon is starting
- **THEN** the request fails and the client can follow the startup steps

## Clients survive the daemon going away
When the daemon is unavailable or the connection drops, the UI SHALL show a disconnected state and keep retrying, and SHALL reconnect when the daemon returns.
Disconnecting a UI SHALL NOT stop synchronisation.

### Example: Daemon unavailable
- **WHEN** the UI cannot reach the daemon
- **THEN** it shows disconnected and retries

### Example: Daemon returns
- **WHEN** the daemon comes back
- **THEN** the UI reconnects without a restart

## Old terms and tags stay until the user deletes them
CloudSync SHALL never delete, change or empty the categories, terms and tags it holds from when it classified files, except that a tag goes with its file when CloudSync stops tracking that file.
It SHALL answer two read-only requests about them, so the photo and file manager can copy them once: `GetClassificationTerms` for the categories and terms, and `ListUserFileTags` for the tags the user or another program added to files that are stored somewhere.
Without the tables, or without a single category in them, it SHALL answer as it does a request it does not know, and sync as usual.
With only some of the tables, or in recovery mode, it SHALL answer with a failure, so the copy waits instead of taking the tags for never there.

### Example: Update from a version that classified files
- **WHEN** CloudSync updates a database with terms and tags
- **THEN** every one of them is still there afterwards, automatic tags included

### Example: Tables deleted by the user
- **WHEN** the user has deleted the old tables and starts the daemon
- **THEN** it syncs as before, and tells the photo and file manager that it holds no classifications

### Example: File no longer tracked
- **WHEN** a file is deleted on both sides
- **THEN** its tags go with it, and every term stays
