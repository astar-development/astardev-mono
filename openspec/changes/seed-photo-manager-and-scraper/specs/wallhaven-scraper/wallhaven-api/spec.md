# Spec Delta

## Purpose

Defines how the Wallhaven scraper talks to Wallhaven: which requests carry the API key, the request rate, retries after `429 Too Many Requests`, timeouts, the pause between requests, and what counts as a usable response.

## ADDED Requirements

### Requirement: API key only on API requests
The API key SHALL be sent as the `X-API-Key` header on requests whose path starts with `/api/` and only when a key is set.
Every other request, such as an image download, SHALL be sent without the header, even if one was added.

#### Scenario: Image download
- **WHEN** a wallpaper image is downloaded from Wallhaven's image host
- **THEN** the request carries no `X-API-Key` header

### Requirement: Rate limit
At most 40 API requests SHALL be sent in any one-minute window; further API requests SHALL queue, oldest first, until a permit is free.
Image downloads SHALL not take a permit.
While a request waits for a permit, the Run page SHALL show that requests are queued.

#### Scenario: 41st request in a minute
- **WHEN** 40 API requests were sent in the last minute
- **THEN** the next API request waits and the Run page shows it is queued

### Requirement: Retry after 429
A `429` response to any request SHALL be retried up to 3 times, each after the `Retry-After` delay, or the time until the `Retry-After` date, or 1 minute when the response gives neither.
While a request backs off, the Run page SHALL count down the whole seconds left until the retry.
After the third retry the `429` SHALL be returned as a failure.

#### Scenario: Retry-After 5
- **WHEN** Wallhaven answers `429` with `Retry-After: 5`
- **THEN** the request is sent again after 5 seconds

### Requirement: Timeouts
Each attempt SHALL get 1 minute to its response headers; the queue for a permit and the waits between retries SHALL not be timed.
An image body SHALL get 5 minutes once its headers arrived.
A timeout SHALL fail that request with a reason; only the user's cancel SHALL stop the run.

#### Scenario: Slow page
- **WHEN** a search page sends no headers within a minute
- **THEN** that page fails with "The request timed out." and the run carries on as for any failed page

### Requirement: Pacing
A random pause of 2 to 3 seconds SHALL come before each page after the first and before each image download.

#### Scenario: Two pages
- **WHEN** a search has two pages
- **THEN** the second page is requested 2 to 3 seconds after the first page's downloads finish

### Requirement: Usable responses
A search or wallpaper detail response that is not JSON SHALL fail with a reason saying search paths must use the API (`/api/v1/search`).
An empty response SHALL fail with a reason.
A non-success status SHALL fail the request.

#### Scenario: Web search path
- **WHEN** a search path points at Wallhaven's web search and Wallhaven answers with HTML
- **THEN** the page fails with a reason naming the API search path
