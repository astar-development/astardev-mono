namespace AStarDev.CloudSync.Presentation.Localisation;

/// <summary>Picks the singular or plural wording of a text that holds a count.</summary>
internal static class LocalisationCounting
{
    private const string SingularSuffix = ".One";

    /// <summary>Formats <paramref name="key"/>, or the key named <c>{key}.One</c> when <paramref name="count"/> is exactly one.</summary>
    /// <param name="localisation">Supplies the texts.</param>
    /// <param name="key">The plural text.</param>
    /// <param name="count">The count that chooses the wording. Pass it in <paramref name="parameters"/> too when the text shows it.</param>
    /// <param name="parameters">The placeholders of the text.</param>
    public static string FormatCount(this ILocalisationService localisation, LocalisationKey key, long count, params (string Name, object? Value)[] parameters)
        => localisation.Format(count == 1 ? LocalisationKey.From($"{key}{SingularSuffix}") : key, parameters);
}
