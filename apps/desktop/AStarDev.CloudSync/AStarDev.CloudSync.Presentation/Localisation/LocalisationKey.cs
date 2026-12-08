namespace AStarDev.CloudSync.Presentation.Localisation;

/// <summary>A key in the UI's localisation catalogue.</summary>
public readonly record struct LocalisationKey
{
    private LocalisationKey(string value) => Value = value;

    internal string Value { get; }

    internal static LocalisationKey From(string value) => new(value);

    /// <inheritdoc/>
    public override string ToString() => Value;
}
