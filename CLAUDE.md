# AStarDev mono-repo

.NET 11, C#, solution `AStarDev.slnx`. Apps in `apps/`, shared packages in `nuget-packages/`.
Architecture docs in `docs/architecture/` = source of truth; start at `00 architecture-index.md`. Code and docs contradict: ask before changing either.

## Working with the user

- Never guess what user did, which accounts, data or state they had, or how they reproduced problem. Not in evidence (code, logs, dumps, tests): ask. State unverified causes as questions, not facts.

## UI organization

- Organize the UI by functional area, keeping views in an area's `Views` subfolder and its ViewModels and related code alongside. `ViewLocator` supports the `.Views.` namespace convention; update it if moving views out of that subfolder.

## Build and test

- Build: `dotnet build` (must finish 0 errors, 0 warnings).
- Tests use xunit v3 on Microsoft.Testing.Platform. `dotnet test` from repo root can fail with `Unknown option '--report-trx'`; run test assemblies directly:
  `dotnet exec <TestsProject>/bin/Debug/net11.0/<TestsProject>.dll`
- Run both `*TestsUnit` and `AStarDev.CloudSync.TestsArchitecture` before finishing. Architecture tests enforce public surface and dependency rules (see `docs/architecture/15`).
- Never call `[Obsolete]` APIs, never suppress warnings (`CS0618`, `ASPIRE*`): switch to replacement warning names. Check test projects too, including `*TestsIntegration`.
- Git: conventional commits (`feat(scope): subject`, imperative, lowercase, no trailing period, subject <= 50 chars). See `.github/CONTRIBUTING.md`.

## Formatting and style (enforced by `.editorconfig`; keep new code identical)

- File-scoped namespaces. `using` directives outside namespace, `System.*` first. Implicit usings and nullable enabled.
- Allman braces. 4-space indent in `.cs`, 2-space in project/config files. LF line endings, final newline.
- No braces around single-line body: `if (items.Count == 0) break;`, and `foreach` with one statement on next line without braces. Use braces only when body spans multiple lines.
- Keep call's argument list on one line, even when long (`new ProviderItem(id, path, type, size, modified)`). Break lines only between calls of fluent chain.
- Always write access modifier, including `private` on members and helpers (`private static`, never bare `static`).
- One blank line before `return` that follows other statements. Prefer expression-bodied members for single expressions.
- Make one-statement method body expression-bodied, including test methods, even when expression spans several lines (`=> Should.Throw<...>(...)`).
- Turn guard followed by `return` (`if (x) return a;` then `return b;`) into one conditional return: `return x ? a : b;`. Keep guard form when several guards stack before real work.
- Extract helper when expression in larger member long or repeated. Name it for what it returns (`LocalSide(state)`, `IsBusy(conflict, operations)`), never `Set...`/`Detected` for pure read; no typos. Make helper `private static` when it uses no instance state.
- Indent continuation lines of expression-bodied member one level (4 spaces) from member, not aligned to `=>` or opening bracket.
- No redundant parentheses around condition or `is` pattern in conditional return.
- Add migration only when EF model snapshot changes. Never commit empty migration (new enum value stored as text needs none). After removing one, restore `CloudSyncDbContextModelSnapshot.cs` `LastMigrationId`.
- Use `var` everywhere type apparent or irrelevant.
- Use primary constructors for classes that only capture dependencies; use captured parameters directly.
- Private/internal fields: camelCase, NO underscore prefix, NO `this.` (`commands`, `lifetime`, not `_commands`). Constants: PascalCase. Interfaces: `I` prefix.
- One type per file, named after type. Exception: union and every case type live together in union's file (see `Result.cs`, `Exceptional{T}.cs`, `IpcError.cs`, `ProviderError.cs`). Declare cases first, `union` last.
- Make types `internal sealed` unless part of module's approved public surface. Adding public type means updating `PublicSurfaceArchitectureTestsShouldEnsure`.

## Comments

- No `//` comments. Code needs explaining: rename or extract. Do not add comments when editing; never delete existing ones unless asked.
- Put XML doc comments (`///`) on every public type and member: one-line `<summary>`, `<param>`/`<typeparam>` where they add meaning. Say what it is or why exists, not how.
  - "Public" = every member written `public`, including members of `internal` types, interface members, enum values, records, union case types. Only private members may go undocumented.
  - Docs must be meaningful. Never restate name ("Gets the socket path"). State behaviour caller cannot see from signature: when fails and which error case, defaults, ordering, what `null` or empty means, what safe to call twice.
  - Use `<returns>` to list failure cases of `Result`. Add `<example><code>` for entry points and easy-to-misuse APIs (see `IIpcClient`, `DaemonStatus.cs`).
  - Interface implementations use `/// <inheritdoc/>`. Add `<remarks>` only where implementation differs from contract.
  - Exactly one `<summary>` per member. Every `cref` must resolve from its module (Domain cannot `cref` Ports types; use `<c>` instead).
  - Check before finishing: `dotnet build -p:GenerateDocumentationFile=true` must report no `CS1591`, `CS1572`, `CS1573` or `CS1574` in production projects. Misses `public` members of `internal` types, so check those by reading code.
- No banners, region blocks, commented-out code.

## Error handling

- All failable code uses `AStarDev.FunctionalParadigm` (`Result`/`Option`/`Try`). Never throw unless framework contract forces it (`IHostedService.StartAsync` failing host). Anything expressible as returned `Result` or `Option` must not throw. Unavoidable throw: one-line boundary method, logic in `Result`-returning method behind it.
- Failable methods return `Result<T, TError>` (or `Option`/`Try`) from `AStarDev.FunctionalParadigm`. No exceptions for expected failures, no `try/catch` in application code. Wrap throwing code in `Try.Run` / `Try.RunAsync`, convert with `ToResult`.
- Error types = closed unions of records (`IpcError`, `ProviderError`, `StartupError`). Match exhaustively with `switch`, no `_` default.
- `Domain` must not reference `FunctionalParadigm`; any other module may.
- Cancellation not failure: let `OperationCanceledException` propagate.
- No nulls inside application: absent value is `Option<T>`, never `null`. `null` allowed only at external edge: public API (public type or member of module's approved surface, e.g. `string? name` parameter or nullable return) may accept or return `null`, and converts it at once with `Option.FromNullable`. Internal and private members never take, return or store `null`. Only other exception: framework contracts forcing it (events, `Exception.InnerException`).

## Logging

- Log with `[LoggerMessage]` source-generated methods in `<Module>Log` class, never `logger.LogX(...)` directly. Event id comes from module's 1000-block (SyncEngine 1000, IPC 2000, OneDrive 3000, Persistence 4000, Observability 5000, Daemon 6000, UI 7000, SingleInstance 8000, Classification 9000); `LogEventIdsArchitectureTestsShouldEnsure` enforces it. CA1848 is error in `.editorconfig` and `LoggingArchitectureTestsShouldEnsure` fails on any production call to `LoggerExtensions`. See `docs/runbooks/cloudsync-observability.md`.

## Async

- Every async method takes `CancellationToken cancellationToken` as LAST parameter, passes it to everything awaited, honours it, has test proving cancellation.
- No `.Result`, `.Wait()`. Use `ConfigureAwait(false)` in library code (`FunctionalParadigm`).

## Composition

- Keep each app's whole service graph in one `internal static` extension method in app project (`DaemonServiceCollectionExtensions.AddCloudSyncDaemon`). `Program.cs` only creates builder, calls that method, runs host. Never register services inline in `Program.cs`.
- Register new services, options, hosted services inside that method, in start order.

## Tests

- Resolve DI-needing tests from real composition: build host with app's `Add...` method (see `DaemonTestHost`), feed test values through configuration. Never hand-build `ServiceCollection` or register partial graph in test. Replace only what doc 14 allows (Persistence, Provider, Telemetry, Time), after calling real method.
- Cover wiring itself with `<Extensions>Should` class against real host: registration order, options binding, app answering end to end.
- Unit test of one class may construct it directly with fakes (`FakeStage`, `FakeIpcServer`) when it needs failing or recording collaborator real wiring cannot give.
- One test project per module, `<Module>.TestsUnit`; architecture rules only in `AStarDev.CloudSync.TestsArchitecture`. Do not mix.
- Test class: `<Subject>Should`, sealed, public. Test method: snake_case sentence completing "Subject should ..." (`return_a_failure_for_a_frame_that_is_not_an_envelope`).
- Use xunit v3 + Shouldly only. Use `TestContext.Current.CancellationToken`, never `CancellationToken.None`, in tests.
- Union values are structs: assert on `.Value` (`result.Value.ShouldBeOfType<Ok<int>>()`), use `ShouldBe`, not `ShouldBeSameAs`.
- New behaviour: write failing test first.

## Before finishing a change

1. `dotnet build` clean.
2. All test assemblies pass (command above).
3. XML doc check above clean; DI tests go through real composition.
4. No `//` comments, no underscore fields, no stray files (delete `Class1.cs` placeholders when module gets real types; update architecture placeholder list then).

## graphify

Project has knowledge graph at graphify-out/ with god nodes, community structure, cross-file relationships.

Rules:
- When graphify-out/graph.json exists, run `graphify query "<question>"` before first grep, search or source-file read for codebase question, and put this rule in every subagent prompt that explores code. Read raw files only for lines graph or earlier read already located. Use `graphify path "<A>" "<B>"` for relationships and `graphify explain "<concept>"` for focused concepts. Answer under Markdown heading: `graphify section "<heading>"` prints that section's text, no need to open .md. These return scoped subgraph, usually much smaller than GRAPH_REPORT.md or raw grep output.
- If graphify-out/wiki/index.md exists, use it for broad navigation instead of raw source browsing.
- Read graphify-out/GRAPH_REPORT.md only for broad architecture review or when query/path/explain miss needed context.
- The pre-commit hook runs `graphify update .`; manual updates are unnecessary when the hook is enabled.
- Graphify outputs are local and gitignored.
