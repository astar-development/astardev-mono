namespace AStarDev.PhotoAndFileManager.Classification.Transfer;

/// <summary>The file as exported. Its words come from the user's file names, so <see cref="ToString"/> is redacted here and below.</summary>
internal sealed record ExportedFile(int Version, IReadOnlyList<TransferCategory> Categories, IReadOnlyList<ExportedTerm> Terms, IReadOnlyList<ExportedSuggestion> Suggestions)
{
    public override string ToString() => "ExportedFile(redacted)";
}

internal sealed record ExportedTerm(string Text, string Category, string Source, string Status, int ImageCount)
{
    public override string ToString() => "ExportedTerm(redacted)";
}

internal sealed record ExportedSuggestion(string Word, int ImageCount, bool IsFirstName)
{
    public override string ToString() => "ExportedSuggestion(redacted)";
}

/// <summary>What an import reads. Counts and suggestions are left out, so nothing in them can affect the data.</summary>
internal sealed record ImportedFile(int Version, IReadOnlyList<TransferCategory?> Categories, IReadOnlyList<ImportedTerm?> Terms)
{
    public override string ToString() => "ImportedFile(redacted)";
}

internal sealed record ImportedTerm(string Text, string Category, string Source, string Status)
{
    public override string ToString() => "ImportedTerm(redacted)";
}

internal sealed record TransferCategory(string Name)
{
    public override string ToString() => "TransferCategory(redacted)";
}
