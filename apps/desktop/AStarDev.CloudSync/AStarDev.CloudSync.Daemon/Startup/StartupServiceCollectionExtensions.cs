using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Daemon.Startup;

/// <summary>Dependency injection registration for the startup sequence and its stages.</summary>
internal static class StartupServiceCollectionExtensions
{
    /// <summary>Registers the doc 14 stages, with the status channel opened right after process start. Registration order is execution order.</summary>
    public static IServiceCollection AddStartupStages(this IServiceCollection services)
    {
        services.AddSingleton<StartupProgress>();
        services.AddSingleton<IStartupStage, ProcessStartStage>();
        services.AddSingleton<IStartupStage, StatusChannelStage>();
        services.AddSingleton<IStartupStage, InfrastructureInitialisationStage>();
        services.AddSingleton<IStartupStage, StateRecoveryStage>();
        services.AddSingleton<IStartupStage, QueueRecoveryStage>();
        services.AddSingleton<IStartupStage, BackgroundServicesStage>();
        services.AddSingleton<IStartupStage, AcceptConnectionsStage>();
        services.AddSingleton<StartupSequence>();

        return services;
    }
}
