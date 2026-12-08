using System.ComponentModel;

namespace AStarDev.CloudSync.Presentation.Localisation;

/// <summary>Supplies every user-visible text, so no view or view model holds a literal. Raises <see cref="INotifyPropertyChanged.PropertyChanged"/> for <see cref="Language"/> when it changes, so texts can be read again.</summary>
internal interface ILocalisationService : INotifyPropertyChanged
{
    /// <summary>The language of the texts, for example <c>en-GB</c>.</summary>
    public string Language { get; }

    /// <summary>Every language with texts, in ordinal order. Always holds the default language once resources are loaded.</summary>
    public IReadOnlyList<string> Languages { get; }

    /// <summary>
    /// Switches the texts and the culture to <paramref name="language"/>. A language not in <see cref="Languages"/> switches to the default language instead, so the texts never go blank.
    /// Switching to the language already in use changes nothing and raises nothing.
    /// </summary>
    public void Use(string language);

    /// <summary>The text for <paramref name="key"/>. A key missing from <see cref="Language"/> falls back to the default language; a key missing from both comes back as <c>!key!</c> so the gap is visible but never throws.</summary>
    public string Get(LocalisationKey key);

    /// <summary>
    /// The text for <paramref name="key"/> with each <c>{name}</c> placeholder replaced by the matching parameter, formatted by the <see cref="ICultureService"/>.
    /// A placeholder with no parameter stays as written. Never concatenate texts in code; give the template the placeholders instead.
    /// </summary>
    /// <example>
    /// <code>
    /// var text = localisation.Format(DashboardText.Progress_Throughput, ("rate", 1.2));
    /// </code>
    /// </example>
    public string Format(LocalisationKey key, params (string Name, object? Value)[] parameters);
}
