# Web client

Defines what the localhost web client guarantees beyond the shared client behaviour: who can reach it, one daemon connection per browser tab, routes and deep links, and how browser-specific needs such as downloads, folder picking, help links and themes are met.

## Localhost only
The web client SHALL listen on the loopback address only, on a configurable port, and SHALL have no sign-in of its own.

### Example: Another machine
- **WHEN** a request arrives from another machine
- **THEN** it cannot reach the web client

## One connection per browser tab
Each browser tab SHALL own one daemon connection and its own view models, connected when the tab opens and stopped when it closes, so each tab behaves like one desktop client.
Daemon events SHALL be run on the tab's renderer; events arriving before the page is ready SHALL be held and run in order once it is.
When the link comes up, the tab SHALL load the accounts and saved settings.

### Example: Two tabs
- **WHEN** two tabs are open
- **THEN** each has its own connection

### Example: Early event
- **WHEN** a daemon event arrives before the page is ready
- **THEN** it runs once the page is ready, in order

## Routes and deep links
Each screen SHALL have a distinct kebab-case route, with a deep-link target carried as an escaped query value and a blank target ignored.
Navigating SHALL change the address and tell the screen its target, follow addresses the user goes to, refuse an unregistered screen and stay put.
The menu SHALL link every primary screen in order under its localised title; the advanced screens SHALL be reached from Settings.
An address that is no page SHALL answer HTTP 404 with the localised not-found page.

### Example: Unknown address
- **WHEN** the user opens an address that is no page
- **THEN** the localised not-found page is shown with HTTP 404

### Example: Deep link
- **WHEN** a link opens History with an operation id
- **THEN** the address carries the id and History opens that operation

## Shared behaviour on the web
The web pages SHALL use the shared view models, so every shared client requirement holds in the browser, and the status bar SHALL show unknown health while disconnected.
Onboarding, the tray and desktop notifications SHALL remain desktop-only.

### Example: Disconnected
- **WHEN** the daemon link is down
- **THEN** the status bar shows the shared disconnected texts with unknown health

## Server folder picker
The folder picker SHALL browse the server's folders, which are the user's, starting at home.
It SHALL list folders only, in name order, without hidden folders or links, say when a folder cannot be read, and open only names it listed.

### Example: Hidden folders
- **WHEN** the folder picker lists a folder
- **THEN** hidden folders, links and files are left out

## Web themes
The web client SHALL start dark, apply a known theme by name ignoring case and announce the change, refuse an unknown theme and keep the current one, and follow the browser's light or dark preference with the System theme.

### Example: Unknown theme
- **WHEN** a saved theme name is unknown
- **THEN** the current theme stays

## Browser downloads and links
The web client SHALL supply every platform contract the shared view models need: exports are downloaded by the browser, and help links open in a new tab.

### Example: Export
- **WHEN** the user exports from a web page
- **THEN** the browser downloads the file
