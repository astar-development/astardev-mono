namespace AStarDev.WallhavenScraper.Scraping;

public static class CategoryDetector
{
    /// <summary>
    /// Scans a file path from bottom-up (File -> Deepest Folder -> Root)
    /// and returns the most specific matching category, or null if none exist.
    /// </summary>
    public static string? DetectDeepestCategory(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
            return null;

        var remainingPath = fullPath.AsSpan();

        while (TryGetNextSegment(ref remainingPath, out var segment))
        {
            var match = MatchSegment(segment);
            if (match != null)
                return match;
        }

        return null;
    }

    /// <summary>
    /// Splits a single folder or file name into word tokens and checks against known categories.
    /// </summary>
    private static string? MatchSegment(ReadOnlySpan<char> segment)
    {
        while (!segment.IsEmpty)
        {
            var delimiterIndex = segment.IndexOfAny(tokenDelimiters);
            var token = delimiterIndex >= 0
                ? segment[..delimiterIndex]
                : segment;

            if (!token.IsEmpty)
            {
                foreach (var category in categories)
                {
                    if (token.Equals(category.AsSpan(), StringComparison.OrdinalIgnoreCase)) return category;
                }
            }

            segment = delimiterIndex >= 0
                ? segment[(delimiterIndex + 1)..]
                : [];
        }

        return null;
    }

    private static bool TryGetNextSegment(ref ReadOnlySpan<char> remainingPath, out ReadOnlySpan<char> segment)
    {
        remainingPath = remainingPath.TrimEnd(directorySeparators);
        if (remainingPath.IsEmpty)
        {
            segment = [];

            return false;
        }

        var lastSeparatorIndex =
            remainingPath.LastIndexOfAny(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        segment = lastSeparatorIndex >= 0
            ? remainingPath[(lastSeparatorIndex + 1)..]
            : remainingPath;

        remainingPath = lastSeparatorIndex >= 0
            ? remainingPath[..lastSeparatorIndex]
            : [];

        return true;
    }

    private static readonly char[] directorySeparators =
    [
        Path.DirectorySeparatorChar,
        Path.AltDirectorySeparatorChar
    ];

    private static readonly string[] categories =
    [
        "Finance", "HR", "Legal", "Marketing", "Sales",
        "Engineering", "Operations", "Support", "Security", "Compliance",
        "Logistics", "Procurement", "Research", "Design", "Product",
        "Executive", "Training", "Facilities", "Audit", "Strategy"
    ];

    private static readonly char[] tokenDelimiters = ['_', '-', ' ', '.', '(', ')', '[', ']'];
}
