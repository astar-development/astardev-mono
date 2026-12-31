# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Repository overview

.NET monorepo (`net11.0`, single solution `AStarDev.slnx`, central package versions in `Directory.Packages.props`). Contents:

- `apps/desktop/AStarDev.CloudSync/` — OneDrive sync client: headless **Daemon** + Avalonia **UI**, talk over Unix socket IPC. Most code and architecture docs cover this.
- `apps/desktop/AStarDev.WallhavenScraper/` — Avalonia app that scrapes Wallhaven wallpapers and sends their tags to the photo and file manager.
- `apps/desktop/AStarDev.PhotoAndFileManager/` — Avalonia photo and file manager (local only); owns classification, tags, search, statistics and duplicate removal; reads CloudSync's file listing over IPC, never its database (epic #622).
- `apps/Aspire/` — Aspire AppHost runs CloudSync Daemon, UI and Web, the Wallhaven scraper and the photo and file manager together locally, with OTLP telemetry wiring.
- `apps/web/astar-dev-csharp/` (`AStarDev.Web`, Blazor) and `apps/web/fab4kids-csharp/` (`Fab4Kids.Web`) — websites, own CI/deploy workflows.
- Shared libs `AStarDev.FunctionalParadigm` (`Result`/`Option`/`Exceptional` types), `AStarDev.LoggingExtensions`, `AStarDev.LoggingOTel`, `AStarDev.Utilities` are consumed as published NuGet packages.
  Their versions are in `Directory.Packages.props`.
- `docs/behaviour/cloudsync/` and `docs/behaviour/photo-manager/` — behaviour specs: the source of truth for CloudSync and photo and file manager behaviour. Read the relevant spec before changing behaviour, and update it in the same PR as the change.
- `docs/architecture/` — numbered design docs (start at `00 architecture-index.md`): rationale, module boundaries and design constraints. A doc that describes behaviour points at its spec; where they disagree, the spec wins.
- `docs/runbooks/` — manual procedures (fake provider, observability, photo and file manager schedule).

## Target platform

Development and use happen on Fedora 45 with KDE Plasma 6 on Wayland (`XDG_CURRENT_DESKTOP=KDE`). It is not GNOME.
Desktop integration (wallpaper, notifications, tray, autostart, systemd user units) must work on KDE Plasma first, and have a test for it.
Other desktops (GNOME, Cinnamon) are extras.

## Commands

```bash
dotnet restore
dotnet build
dotnet test --solution AStarDev.slnx --filter-not-namespace "*Integration*"   # architecture + unit tests (what CI runs first)
dotnet test --project <path/to/Tests.csproj>                                   # one test project
dotnet test --project <path/to/Tests.csproj> --filter-class "<Namespace.ClassName>"
dotnet test --project <path/to/Tests.csproj> --filter-method "<Namespace.ClassName.MethodName>"
dotnet test --solution AStarDev.slnx --filter-namespace "*Integration*" --filter-not-trait "Speed=Slow"   # integration tests, as CI runs them on a PR
./code-coverage.sh   # clean build, full test run with coverage, opens ReportGenerator HTML report
```

Tests run on **Microsoft.Testing.Platform** (`global.json`), so use MTP filter flags (`--filter-class`, `--filter-namespace`, `--filter-not-namespace`, ...), not VSTest `--filter`.

Run locally:

```bash
dotnet run --project apps/Aspire/AStarDev.AppHost                     # Daemon + UI with dashboard
CloudSync__Provider=Fake CloudSync__FakeTreeSize=20000 Database__Path=/tmp/fake-cloudsync.db \
  dotnet run --project apps/desktop/AStarDev.CloudSync/AStarDev.CloudSync.Daemon   # no OneDrive needed (Debug builds only)
```

Pre-commit hook (`git config core.hooksPath .githooks`) requires `graphify`, runs `graphify update .`.

## CloudSync architecture

Module boundaries defined in `docs/architecture/11 solution-structure-and-module-boundaries.md`, **enforced by NetArchTest** in `AStarDev.CloudSync.TestsArchitecture`. Breaking boundary fails build's test run.

- **Domain** — identities, value objects, entities, rules. Depends on nothing, no I/O, never returns `Result`.
- **Ports** — boundary contracts: `ICloudProvider`, provider models, `ProviderError`, state-store interfaces. Depends on Domain + FunctionalParadigm only.
- **SyncEngine** — reconciliation, operation planning/execution, conflicts, crawl/delta.
- **Persistence** — SQLite/EF Core state store implementing Ports interfaces.
- **OneDrive** — Graph-based `ICloudProvider`; no sync decisions. **FakeProvider** = in-memory alternative for testing.
- **IPC** — Daemon/UI contract; must not depend on UI, Web, Presentation, Daemon or Persistence.
- **Daemon** — runtime host; composes SyncEngine, Persistence, provider.
- **Presentation** — view models, connection, localisation and platform contracts shared by UI and Web; no Avalonia or ASP.NET Core.
- **UI** — Avalonia app; no database, sync or provider logic — talks to Daemon via IPC only.
- **Web** — localhost Blazor Server UI over Presentation; no Avalonia.
- **Errors** — single error-code + help-link contract. **Observability** — logging/metrics/tracing.

Cross-module conventions:

- Do composition (DI registration) only at edges: Daemon, AppHost, UI composition root, tests. Each module exposes `*ServiceCollectionExtensions` for registration.
- I/O-crossing calls return FunctionalParadigm `Result`/`Option` types, not throw.
- Logging must use source-generated `LoggerMessage` (`CA1848` is error); architecture tests check log event IDs.
- Avoid module/folder names like `Common`, `Shared`, `Helpers`, `Utilities`, `Models` — name by responsibility.
- Localise UI strings via `Presentation/Localisation/Strings/<culture>/` (`en-GB`, `es-ES`); add keys for every culture.

## Code and test conventions

- File-scoped namespaces, `using` outside namespace, no `this.` qualification (`.editorconfig`).
- No line in a tracked file may be longer than 300 characters (`max_line_length = 300`).
  Break a long line at the last space before column 300, keeping code idiomatic: one parameter per line, XML doc comments continued on further `///` lines.
  Markdown: one sentence per line; wrap a sentence over 300 characters the same way.
  `tests/AStarDev.Repository.TestsArchitecture` enforces it; generated code, localisation JSON, lock files, test fixture data, SVG and lines with no space before column 300 are exempt.
- Public members need XML doc comments; async methods take `CancellationToken`; never use `.Result`/`.Wait()`.
- In SQLite migrations, never use EF `DropColumn` or `AlterColumn` on a table that has triggers: EF rebuilds the table and drops them.
  Use raw `ALTER TABLE ... DROP COLUMN`, or recreate every trigger in the same migration.
- Tests: xUnit v3 + Shouldly + NSubstitute (bUnit for Blazor). Name test classes `<Subject>Should` or `GivenA<Subject>`; suffix test projects `.TestsUnit`, `.TestsIntegration`, `.TestsArchitecture`. Integration tests selected by namespace containing `Integration`.
- Mark a test that takes over 5 seconds in CI with `[Trait("Speed", "Slow")]`.
  PR and `main` runs leave those out; `.github/workflows/slow-tests.yml` runs them on Sunday nights.
  Run a slow test yourself only when you change the code it covers.
- Never advance a `FakeTimeProvider` once and assume the timer is registered.
  Advance in a loop until the awaited task completes, with a real-time limit.
- Do TDD (`.github/CONTRIBUTING.md`): write failing test first.
- Commits use Conventional Commits: `<type>(<scope>): <subject>`, imperative, lower-case subject.
