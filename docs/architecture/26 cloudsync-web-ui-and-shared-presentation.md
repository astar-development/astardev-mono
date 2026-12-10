# 26 Web UI and Shared Presentation

Findings of spike #594 for the localhost web UI (epic #585), and the shared presentation module both UIs build on.

## Purpose

The web UI must talk to the Daemon exactly as the Avalonia UI does.
The more presentation logic the two UIs share, the more a working web UI also proves the Avalonia UI.
This document records what can be shared, what blocks it, and the module that holds the shared code.

## Summary

- The IPC module is free of Avalonia and UI-thread code. Work on the epic can go ahead.
- Almost every screen ViewModel is already free of Avalonia. Only Search (thumbnails) and the export/import paths need a small refactor.
- A new module, `AStarDev.CloudSync.Presentation`, holds the ViewModels, connection, navigation contract and localisation. Avalonia UI and Web UI each add only views, platform adapters and composition.
- Blazor Server composes the whole presentation graph once per circuit (scoped), so each browser tab behaves like one Avalonia UI instance.

## 1. IPC coupling

`AStarDev.CloudSync.IPC` holds no Avalonia, dispatcher or UI-thread code.

- Project references: Domain, Errors and FunctionalParadigm only (`apps/desktop/AStarDev.CloudSync/AStarDev.CloudSync.IPC/AStarDev.CloudSync.IPC.csproj`).
- Packages: none. `obj/project.assets.json` resolves only those three projects and `Microsoft.NETCore.App`. Avalonia appears there only in the central package version list, which every project gets from `Directory.Packages.props`.
- Source: no `Avalonia`, `Dispatcher` or `SynchronizationContext` reference anywhere in the module.
- `UnixSocketIpcClient` (`Transport/UnixSocketIpcClient.cs`) completes requests through `TaskCompletionSource` with `RunContinuationsAsynchronously`, and calls event handlers on its own read-loop thread. It never captures or assumes a UI context.
- Lifetime: one client is one connection (`Transport/IIpcClient.cs`). The only public way to build one is `UnixSocketIpc.CreateClient(socketPath)` (`Transport/UnixSocketIpc.cs`); the class itself is `internal`.
- The module has no `*ServiceCollectionExtensions`. The Avalonia UI registers a `Func<IIpcClient>` itself (`AStarDev.CloudSync.UI/Composition/UiServiceCollectionExtensions.cs`), using `DaemonSocketPath` (`AStarDev.CloudSync.UI/Connection/DaemonSocketPath.cs`) to find the socket.

Consequence: Blazor Server can use the IPC client unchanged.
Marshalling daemon events onto a UI thread is already the caller's job, and the presentation layer already does it (see section 3).

The existing rule in `IpcArchitectureTestsShouldEnsure` forbids UI, Daemon and Persistence.
It gains `Avalonia`, `Microsoft.AspNetCore`, `AStarDev.CloudSync.Presentation` and `AStarDev.CloudSync.Web`, so the finding stays true.

## 2. Shareable ViewModels

ViewModels use CommunityToolkit.Mvvm (`ObservableObject`, `[ObservableProperty]`, `RelayCommand`), which has no UI framework dependency and works in Blazor.
The only Avalonia types outside views, platform adapters and the application shell are:

- `Search/IThumbnailLoader.cs`, `Search/SearchResultRowViewModel.cs` and `Search/ThumbnailLoader.cs` (`Avalonia.Media.IImage`, `Bitmap`).
- `Localisation/LocExtension.cs` (XAML markup extension).
- `Theming/ThemeService.cs`, `Presentation/ViewLocator.cs`, `Platform/Avalonia*.cs`, `Tray/AvaloniaShell.cs`, `Tray/TrayIconFactory.cs`, `Application/Program.cs`, `Composition/UiServiceCollectionExtensions.cs`.

Per screen (paths under `apps/desktop/AStarDev.CloudSync/AStarDev.CloudSync.UI/`):

| Screen | ViewModels | Verdict | Notes |
|---|---|---|---|
| Dashboard | `Dashboard/DashboardViewModel.cs`, `Dashboard/IpcDashboardSource.cs` and records | As-is | Uses `Func<INavigationService>`, `IDashboardSource`, `ConnectionViewModel`. |
| Activity | `Activity/ActivityViewModel.cs`, `Operations/*` | As-is | Live rows come from `ConnectionViewModel` events. |
| Queue | `Queue/QueueViewModel.cs`, `Queue/DeadLetterRowViewModel.cs`, `Operations/*` | As-is | Needs an `IUriLauncher` for help links; the interface moves, each UI supplies one. |
| History | `History/HistoryViewModel.cs`, `Operations/*` | Small refactor | Export goes through `Exports/ExportCommand.cs`, see below. |
| Audit | `Audit/AuditViewModel.cs` | Shared in #592 | Export through `ExportCommand`; Web's `IExportSink` streams it to the browser as a download. |
| Conflicts | `Conflicts/*` | As-is | |
| Search | `Search/SearchViewModel*.cs`, row ViewModels, `Search/ThumbnailRows.cs` | Shared in #590 | The row holds a local image path; Avalonia decodes it in the UI and Web streams it through a bounded thumbnail endpoint. |
| Classifications | `Classifications/*` | Shared in #591 | Export through `ExportCommand`. Import through `IFilePicker.PickOpenFileAsync`; Web's `BrowserFilePicker` uploads the `InputFile` choice to a temporary copy, deleted after the import. |
| Providers | `Providers/*` | Shared in #593 | Needs `IUriLauncher`. Connecting sends `ConnectAccount`, so the login runs in the Daemon and works from the web page `/providers`. |
| Settings | `Settings/*` | Shared in #593 | Needs `IThemeService` and `Func<INotificationService>` from each UI. Web page `/settings`; its Advanced section opens the four Diagnostics pages, as Avalonia does. |
| Sync scopes | `SyncScopes/*` (in Settings, Providers, Onboarding) | Shared in #593 | Needs `IFolderPicker`. Web's `ServerFolderPicker` browses the server's folders, which are the user's: home first, folders only, no hidden folders or links. |
| Metrics, Logs, Traces, Diagnostics | `Diagnostics/*` | Shared in #592 | Only `Func<IIpcClient>`, `TimeProvider`, localisation. `UiLog` stays in the UI. Web routes: `/metrics`, `/logs`, `/traces`, `/diagnostics`; off the rail, as in Avalonia; Settings > Advanced links them (#593). |
| Connection and status bar | `Connection/*`, `Home/StatusBarViewModel.cs`, `Home/StatusIndicatorViewModel.cs` | As-is | Dispatch is injected as `Action<Action>` (see section 3). |
| Onboarding | `Onboarding/*` | As-is, but not shared yet | Epic #585 keeps onboarding in the Avalonia UI for now. |
| Shell | `Home/MainViewModel.cs`, `Localisation/LanguageRefresh.cs`, `Navigation/NavigationService.cs` | Avalonia-only | Blazor's router and layout replace them. #593 moved `RefreshCoordinator`, `SettingsStartup` (web `MainLayout` resolves both per circuit) and `DestinationViewModel`. |

Refactors needed:

- **Search thumbnails (implemented in #590).** The shared row holds the file path and each UI renders the thumbnail.
  Avalonia keeps `ThumbnailLoader` in the UI; Web serves the image from a minimal-API endpoint.
  Both implementations keep the current rule: never read a file the OS marks as online-only.
- **Export.** `ExportCommand` asks for a save path first, then fetches and writes. Split it into a shared fetch (`IQuery<ExportView>` to bytes) and an `IExportSink` per UI: Avalonia picks a path and writes the file; web streams the bytes to the browser as a download.
- **Visibility.** Most ViewModels are `internal`. Keep them `internal` and add `InternalsVisibleTo` for the UI, Web and their test projects, rather than widening the public surface (which would need XML docs on every member and changes `PublicSurfaceArchitectureTestsShouldEnsure`).
- **Localisation catalogue.** `LocalisationCatalogue.LoadAll(typeof(App).Assembly)` reads the embedded strings from the UI assembly. It must read them from the Presentation assembly once the JSON moves there.

## 3. Blazor Server fit

### DI lifetimes

The Avalonia UI registers everything as a singleton, because one process is one user and one window.
In Blazor Server a scope is one circuit, which is one browser tab.

Decision: register the shared presentation graph **scoped** in the web app, including `ConnectionViewModel`.
Each tab then owns one daemon connection and one event subscription, which is exactly what one Avalonia UI instance does.
Process-wide, stateless services stay singletons: `TimeProvider`, `Func<IIpcClient>`, the loaded localisation catalogues.

Reasons:

- Several ViewModels subscribe to `ConnectionViewModel` events and `PropertyChanged` without unsubscribing,
  for example `Operations/OperationListViewModel.cs`, `Conflicts/ConflictsViewModel.cs` and `Classifications/ClassificationReclassifyViewModel.cs`.
  With the publisher in the same scope, the whole graph is collected with the circuit, so no unsubscribe refactor is needed.
- A per-circuit connection posts its events to that circuit's dispatcher only.
- The cost, one socket per open tab, is negligible for a single-user localhost site.

`ConnectionViewModel.RunAsync(CancellationToken)` has no `Dispose`; the web app starts it per circuit with a token cancelled when the circuit closes (a `CircuitHandler` or the root layout's `DisposeAsync`).

The shared module exposes one registration method that takes the lifetime, so both composition roots register the same types:
`AddCloudSyncPresentation(this IServiceCollection services, ServiceLifetime lifetime, Func<IServiceProvider, Action<Action>> post)`.
`post` is resolved per lifetime, so the web app hands each circuit's view models that circuit's `CircuitDispatcher.Post`.

### Threading

There is already one abstraction: `Action<Action> post`, passed to `ConnectionViewModel`, `StartupMessagesViewModel` and `DesktopNotificationPresenter`.
Daemon events are the only code that runs off the UI thread, and `ConnectionViewModel` posts every event through `post` before raising it (`Connection/ConnectionViewModel.cs`, the `OnEvent` handlers).
Commands run from UI events, and their `await` continuations come back on the captured context in both frameworks (Avalonia's dispatcher, Blazor's renderer synchronisation context).

- Avalonia passes `action => Dispatcher.UIThread.Post(action)`, as today.
- Web registers a scoped `CircuitDispatcher` whose `Post` calls the circuit's `ComponentBase.InvokeAsync`. The root layout attaches it in `OnInitialized`; events that arrive before that are queued.

Blazor components re-render on ViewModel changes through one base component that subscribes to `INotifyPropertyChanged` (and `INotifyCollectionChanged` for lists) and calls `InvokeAsync(StateHasChanged)`.

### Navigation

`ScreenId`, `ScreenIds` and `IScreen` (`Navigation/`) move to Presentation unchanged.
`INavigationService` moves too; ViewModels call it (`DashboardViewModel`, `ProvidersViewModel`, `SettingsViewModel`), so both UIs must supply it.

- Avalonia keeps `NavigationService`, which switches between singleton `IScreen` instances.
- Web implements `INavigationService` over `NavigationManager`: `ScreenId` maps to the route `/{screen-id in kebab case}`, and `targetId` to a query string value. `Current` resolves the scoped `IScreen` for the current route.

Screens whose ViewModels live in Presentation (Dashboard and Activity so far) are registered by `AddCloudSyncPresentation`, each as itself and as an `IScreen`, the same instance per lifetime.
The Avalonia composition still discovers its own screens by scanning the UI assembly, and `ViewLocator` finds the view of a shared ViewModel under the same path in the UI assembly (`Presentation.Dashboard.DashboardViewModel` shows `UI.Dashboard.Views.DashboardView`).
A web page offers a link to another screen only once that screen is registered, so a link never leads nowhere while the screen's page is still to come.
Unmatched web URLs return HTTP 404 and render the localised not-found page; API responses retain their own error handling.

`ScreenId` has no entries for Operations, Sync scopes, Errors or Exports: those are parts of other screens, not screens.

### Localisation

`ILocalisationService`, `LocalisationService`, `ICultureService`, `CultureService`, `LocalisationCatalogue`, `LocalisationKey` and the `*Text` key classes are Avalonia-free and move to Presentation.
`Localisation/Strings/<culture>/*.json` moves with them as embedded resources, so both UIs show the same text in `en-GB` and `es-ES`.
`LocExtension` (XAML markup) stays in the Avalonia UI. Web uses a small helper or `@Localisation.Get(key)` in Razor.
Strings only the web needs go in new JSON files in the same folders (`Web.json`, `FolderPicker.json`), with keys for every culture.

## 4. Avalonia-only parts

These stay in `AStarDev.CloudSync.UI`:

- Application shell and startup: `Application/*` (`App`, `Program`, `InstanceStartup`, `InstanceHold`) and the single-instance lock (`AStarDev.SingleInstance`).
- Windows and the shell ViewModels: `Home/MainViewModel.cs`, `Navigation/NavigationService.cs`, `Localisation/LanguageRefresh.cs`.
- Tray: `Tray/*`.
- Desktop notifications: `Notifications/NotifySendNotifier.cs`, `Notifications/DesktopNotificationPresenter.cs` and `Notifications/DaemonNotificationBridge.cs`.
  The `INotificationService` contract, its records, `INotificationPresenter` and `NotificationService` moved to Presentation in #586: the service takes a delegate that opens a target instead of `TrayLifecycle`, so the web reuses it with an in-page presenter.
- Onboarding (first-run OneDrive login), until a later epic shares it.
- Theming implementation: `Theming/ThemeService.cs`, `Themes/`. `IThemeService` moves.
- Platform adapters: `Platform/AvaloniaFilePicker.cs`, `Platform/AvaloniaFolderPicker.cs`, `Platform/AvaloniaUriLauncher.cs`, `Search/ThumbnailLoader.cs`. The interfaces move.
- View bindings: every `.axaml` view, `Presentation/ViewLocator.cs`, `Localisation/LocExtension.cs`, value converters.
- Composition: `Composition/UiServiceCollectionExtensions.cs` (it keeps only Avalonia registrations and calls the shared method).

## Proposed module: AStarDev.CloudSync.Presentation

Folder `apps/desktop/AStarDev.CloudSync/AStarDev.CloudSync.Presentation/`, with `AStarDev.CloudSync.Presentation.TestsUnit`.
The name says what it owns: presentation state and behaviour, with no views.

Contents, by folder, keeping today's namespaces under the new root:

- Screens: `Connection`, `Dashboard`, `Activity`, `Queue`, `History`, `Audit`, `Operations`, `Conflicts`, `Search`, `Classifications`, `Providers`, `Settings`, `SyncScopes`, `Diagnostics`, `Exports`.
- Contracts: `Navigation` (contract only), `Localisation` (no `LocExtension`), `Platform` (interfaces only), `Theming` (interface only), `Notifications` (contract only), `Presentation/ViewModelBase.cs`, `Errors/UiErrorCodes.cs`.

References: IPC, Errors, Observability, FunctionalParadigm, CommunityToolkit.Mvvm, Microsoft.Extensions.DependencyInjection.Abstractions.
`DaemonSocketPath` and the `Func<IIpcClient>` registration move here, so both UIs find the socket the same way.

Code moves in steps, one screen per slice, so the Avalonia UI stays green after every PR.
Existing UI unit tests move with the code they test; `AStarDev.CloudSync.UI.Layout.TestsUnit` (headless Avalonia) stays.

### Architecture rules

New and changed NetArchTest rules in `AStarDev.CloudSync.TestsArchitecture`:

| Assembly | Must not depend on |
|---|---|
| Presentation | `Avalonia`, `Microsoft.AspNetCore`, `AStarDev.CloudSync.UI`, `AStarDev.CloudSync.Web`, and everything Web must not depend on |
| Web | `Avalonia`, `AStarDev.CloudSync.UI`, `AStarDev.CloudSync.Daemon`, `AStarDev.CloudSync.Persistence`, `AStarDev.CloudSync.SyncEngine`, `AStarDev.CloudSync.Classification`, `AStarDev.CloudSync.Ports`, `AStarDev.CloudSync.OneDrive`, `AStarDev.CloudSync.FakeProvider` |
| UI | `Microsoft.AspNetCore`, `AStarDev.CloudSync.Web` (plus its existing rules) |
| IPC | adds `Avalonia`, `Microsoft.AspNetCore`, `AStarDev.CloudSync.Presentation`, `AStarDev.CloudSync.Web` |

`LogEventIdsArchitectureTestsShouldEnsure` gets an event ID range for Presentation and Web, and `LoggingArchitectureTestsShouldEnsure` lists both assemblies.

## Web-specific parts

- Blazor Server, interactive server render mode, Kestrel bound to `127.0.0.1` only, no authentication.
- Platform adapters: `IUriLauncher` (opens a new tab via JS), `IFolderPicker` (server-side folder browser), `IFilePicker` open (upload to a temporary file), `IExportSink` (browser download), `IThemeService` (CSS class on the root element), `INotificationService` (in-page notifications only).
- `CircuitDispatcher`, the ViewModel base component, the `NavigationManager`-backed `INavigationService`, and a thumbnail endpoint.

## Slice plan

- #586 creates `AStarDev.CloudSync.Presentation` with the connection, status bar, navigation contract, localisation and platform interfaces, rewires the Avalonia UI to it, then adds the web skeleton on top.
- #587 to #593 each move one group of ViewModels into Presentation (with their tests) and add the Razor pages.
- Each page slice depends only on #586. Slices that touch the same composition files will conflict textually; rebase, do not redesign.

## Related documents

- 07 Daemon and UI IPC Contract.
- 11 Solution Structure and Module Boundaries.
- 15 Architecture Testing and Governance.
- 18 UI Architecture, Theming and Localisation.
- 19 Navigation and Screen Architecture.
