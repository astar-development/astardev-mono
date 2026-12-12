namespace AStarDev.CloudSync.Presentation.Search;

/// <summary>One entry of the account dropdown on the Search screen.</summary>
/// <param name="Id">The account; <see langword="null"/> for every account.</param>
/// <param name="Name">The text shown for it.</param>
internal sealed record SearchAccountChoice(Guid? Id, string Name)
{
    /// <summary>A key a web select can carry: the id, or empty for every account.</summary>
    public string Key => Id?.ToString() ?? string.Empty;

    /// <summary>Returns <see cref="Name"/>, which a dropdown shows.</summary>
    public override string ToString() => Name;
}
