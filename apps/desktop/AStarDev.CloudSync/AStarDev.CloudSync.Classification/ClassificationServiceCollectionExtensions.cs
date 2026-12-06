using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.Classification.Engine;
using AStarDev.CloudSync.Classification.Integration;
using AStarDev.CloudSync.Classification.Reclassification;
using AStarDev.CloudSync.Classification.Seeding;
using AStarDev.CloudSync.Classification.Suggestions;
using AStarDev.CloudSync.Classification.Transfer;
using AStarDev.CloudSync.Classification.Vocabularies;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AStarDev.CloudSync.Classification;

/// <summary>Registers the file classification engine.</summary>
public static class ClassificationServiceCollectionExtensions
{
    private const string SeedResourcePrefix = "AStarDev.CloudSync.Classification.Seed.";
    private const string ListResourcePrefix = "AStarDev.CloudSync.Classification.Lists.";

    /// <summary>
    /// Registers the shipped seed and its seeder, the vocabulary provider, <see cref="IClassificationSuggestions"/>, <see cref="IClassificationTermEditor"/>, <see cref="IClassificationTagger"/>, <see cref="IClassificationTransfer"/>, <see cref="IClassificationReclassifier"/> and
    /// <see cref="IClassificationStartup"/>. The stores come from Persistence, which must be registered first: the item index it registers is wrapped so every crawled or changed file is classified, and the term and category stores are wrapped so every change drops the cached vocabulary.
    /// Nothing touches the database until <see cref="IClassificationStartup.RunAsync"/> runs.
    /// </summary>
    /// <param name="services">The collection to add the classification services to.</param>
    /// <returns>The same collection, for chaining.</returns>
    /// <example>
    /// <code>
    /// builder.Services.AddCloudSyncPersistence().AddClassification();
    /// await provider.GetRequiredService&lt;IClassificationStartup&gt;().RunAsync(cancellationToken);
    /// </code>
    /// </example>
    public static IServiceCollection AddClassification(this IServiceCollection services)
    {
        RegisterClassificationServices(services);
        RegisterReclassification(services);
        DecorateStorage(services);

        return services;
    }

    private static void RegisterClassificationServices(IServiceCollection services)
    {
        services.AddSingleton<IClassificationSeedSource>(_ => new EmbeddedClassificationSeedSource(typeof(ClassificationServiceCollectionExtensions).Assembly, SeedResourcePrefix));
        services.AddSingleton<IClassificationVocabularyProvider, ClassificationVocabularyProvider>();
        services.AddSingleton<IClassificationSignal, ExtensionSignal>();
        services.AddSingleton<IClassificationSignal, FolderSegmentSignal>();
        services.AddSingleton<IClassificationSignal, DictionaryTermSignal>();
        services.AddSingleton<FileClassifier>();
        services.AddSingleton(_ => new EmbeddedWordLists(typeof(ClassificationServiceCollectionExtensions).Assembly, ListResourcePrefix));
        services.AddSingleton<IKnownWordList>(provider => provider.GetRequiredService<EmbeddedWordLists>());
        services.AddSingleton<IFirstNameList>(provider => provider.GetRequiredService<EmbeddedWordLists>());
        services.AddSingleton<IClassificationSuggestions, ClassificationSuggestions>();
        services.AddSingleton<IClassificationTermEditor, ClassificationTermEditor>();
        services.AddSingleton<IClassificationTagger, ClassificationTagger>();
        services.AddSingleton<IClassificationTransfer, ClassificationTransfer>();
        services.AddSingleton<ClassificationSeeder>();
    }

    private static void RegisterReclassification(IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(ReclassifyOptions.Default);
        services.AddSingleton<ReclassificationPass>();
        services.AddSingleton<ReclassifyRunHistory>();
        services.AddSingleton<IClassificationReclassifier, ClassificationReclassifier>();
        services.AddSingleton<IClassificationStartup, ClassificationStartup>();
    }

    private static void DecorateStorage(IServiceCollection services)
    {
        Decorate<IItemIndexStore>(services, (provider, inner) => ActivatorUtilities.CreateInstance<ClassifyingItemIndexStore>(provider, inner));
        Decorate<ITermStore>(services, (provider, inner) => new InvalidatingTermStore(inner, provider));
        Decorate<ICategoryStore>(services, (provider, inner) => new InvalidatingCategoryStore(inner, provider));
    }

    private static void Decorate<TService>(IServiceCollection services, Func<IServiceProvider, TService, TService> wrap)
        where TService : class
    {
        var original = services.LastOrDefault(descriptor => descriptor.ServiceType == typeof(TService));
        if (original is null) return;

        services.Remove(original);
        services.Add(ServiceDescriptor.Describe(typeof(TService), provider => wrap(provider, (TService)Inner(provider, original)), original.Lifetime));
    }

    private static object Inner(IServiceProvider provider, ServiceDescriptor original) =>
        original.ImplementationInstance ?? original.ImplementationFactory?.Invoke(provider) ?? ActivatorUtilities.CreateInstance(provider, original.ImplementationType!);
}
