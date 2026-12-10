using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.SyncScopes;

namespace AStarDev.CloudSync.Presentation.Providers;

/// <summary>The shared view models behind setting up an account, used by the Providers screen, the Settings screen and the first-run flow. Owns and disposes none of them.</summary>
/// <param name="Accounts">The connected accounts.</param>
/// <param name="Connect">Performs the sign-in.</param>
/// <param name="Folders">The remote folder tree of the sync root step.</param>
/// <param name="Selection">The ticked folders and local folder of the sync root step.</param>
/// <param name="Connection">The daemon link and what it pushed.</param>
internal sealed record AccountSetupViewModels(AccountsViewModel Accounts, ConnectViewModel Connect, FolderTreeViewModel Folders, ScopeSelectionViewModel Selection, ConnectionViewModel Connection);
