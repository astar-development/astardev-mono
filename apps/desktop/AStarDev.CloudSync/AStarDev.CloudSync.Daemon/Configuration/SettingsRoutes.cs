using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for reading and changing settings.</summary>
internal sealed class SettingsRoutes(SettingsQuery settings, SetSettingHandler setSetting, SetAccountConcurrencyHandler setAccountConcurrency) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapQuery<GetSettings, SettingsView>(settings.HandleAsync);
        server.MapCommand<SetSetting>(setSetting.HandleAsync);
        server.MapCommand<SetAccountConcurrency>(setAccountConcurrency.HandleAsync);
    }
}
