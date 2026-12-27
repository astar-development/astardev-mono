namespace AStarDev.PhotoAndFileManager.Classification.Screen;

/// <summary>One term of the terms list.</summary>
/// <param name="Id">The term.</param>
/// <param name="Text">Its text, as the edit form starts with.</param>
/// <param name="CategoryId">Its category.</param>
/// <param name="Ignored">Whether it is ignored.</param>
/// <param name="Header">The text, saying when it is ignored.</param>
/// <param name="Detail">Its category, source and file count.</param>
internal sealed record TermRow(Guid Id, string Text, Guid CategoryId, bool Ignored, string Header, string Detail)
{
    /// <summary>Returns a redacted form, because a term can come from the user's file names.</summary>
    public override string ToString() => "TermRow(redacted)";
}
