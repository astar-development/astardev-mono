using AStarDev.CloudSync.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>Registers OneDrive as the cloud provider.</summary>
public static class OneDriveServiceCollectionExtensions
{
    private const string GraphBaseAddress = "https://graph.microsoft.com/v1.0/";

    /// <summary>
    /// Registers <see cref="ICloudProvider"/> backed by OneDrive, with its settings from the <c>OneDrive</c> configuration section, the Secret Service token cache,
    /// and Graph clients per account, each sending only its own account's access token. Nothing contacts Microsoft until <see cref="ICloudProvider.ConnectAsync"/> runs.
    /// A <c>OneDrive:StallTimeout</c> that is not positive, or longer than a timer can wait, makes the host fail to start with an <see cref="OptionsValidationException"/>.
    /// </summary>
    /// <param name="services">The collection to add the provider to.</param>
    /// <returns>The same collection, for chaining.</returns>
    /// <example>
    /// <code>
    /// builder.Services.AddOneDriveProvider();
    /// var result = await provider.GetRequiredService&lt;ICloudProvider&gt;().ConnectAsync(cancellationToken);
    /// </code>
    /// </example>
    public static IServiceCollection AddOneDriveProvider(this IServiceCollection services)
    {
        services.AddOptions<OneDriveSettings>().BindConfiguration(OneDriveSettings.ConfigurationSection).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OneDriveSettings>, OneDriveSettingsValidator>());
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<OneDriveTelemetry>();
        services.AddSingleton<ITokenCacheStore>(_ => new SecretToolTokenCacheStore());
        services.AddSingleton(provider => CreateAccounts(provider.GetRequiredService<OneDriveTelemetry>(), provider.GetRequiredService<IOptions<OneDriveSettings>>().Value.StallTimeout));
        services.AddSingleton<ReauthenticationMarker>();
        services.AddSingleton<ICloudProvider, OneDriveProvider>();

        return services;
    }

    private static OneDriveAccounts CreateAccounts(OneDriveTelemetry telemetry, TimeSpan stallTimeout)
        => new(holder => new AccountClients(
            holder,
            new RootEnumerator(CreateGraphClient(holder), telemetry),
            new ItemTransfer(CreateGraphClient(holder), new HttpClient(new SocketsHttpHandler()) { Timeout = Timeout.InfiniteTimeSpan }, stallTimeout, ItemTransfer.DefaultChunkSize, telemetry.Provider)));

    private static HttpClient CreateGraphClient(AccessTokenHolder holder)
        => new(new BearerTokenHandler(holder) { InnerHandler = new SocketsHttpHandler() }) { BaseAddress = new Uri(GraphBaseAddress) };
}
