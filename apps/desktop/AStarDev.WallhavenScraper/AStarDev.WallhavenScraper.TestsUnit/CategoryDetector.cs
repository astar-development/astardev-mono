namespace AStarDev.Scratch.Tests.Unit;

public static class CategoryDetector
{// Add this field alongside TokenDelimiters
private static readonly char[] DirectorySeparators =
{
    Path.DirectorySeparatorChar,
    Path.AltDirectorySeparatorChar
};

    private static readonly string[] Categories =
    {
        "Finance", "HR", "Legal", "Marketing", "Sales",
        "Engineering", "Operations", "Support", "Security", "Compliance",
        "Logistics", "Procurement", "Research", "Design", "Product",
        "Executive", "Training", "Facilities", "Audit", "Strategy"
    };

    // Characters that separate words inside folder/file names (e.g., "Q1_Finance-2026.pdf")
    private static readonly char[] TokenDelimiters = { '_', '-', ' ', '.', '(', ')', '[', ']' };

    /// <summary>
    /// Scans a file path from bottom-up (File -> Deepest Folder -> Root)
    /// and returns the most specific matching category, or null if none exist.
    /// </summary>
    public static string? DetectDeepestCategory(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
            return null;

        ReadOnlySpan<char> remainingPath = fullPath.AsSpan();

        // Walk backwards segment-by-segment from the file name up to the root directory
        while (!remainingPath.IsEmpty)
        {
            // Trim trailing slashes if any exist
           // Pass the array (which implicitly converts to ReadOnlySpan<char>)
remainingPath = remainingPath.TrimEnd(DirectorySeparators);

            if (remainingPath.IsEmpty) break;

            var lastSlash = remainingPath.LastIndexOfAny(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            // Extract the current segment (starts as the filename, then moves up each folder)
            ReadOnlySpan<char> currentSegment = lastSlash >= 0
                ? remainingPath.Slice(lastSlash + 1)
                : remainingPath;

            // Check if this segment contains a known category token
            var match = MatchSegment(currentSegment);
            if (match != null)
            {
                return match; // Deepest match found—exit early!
            }

            // Move up to the parent directory
            remainingPath = lastSlash >= 0 ? remainingPath.Slice(0, lastSlash) : ReadOnlySpan<char>.Empty;
        }

        return null; // No category found anywhere in the path
    }

    /// <summary>
    /// Splits a single folder or file name into word tokens and checks against known categories.
    /// </summary>
    private static string? MatchSegment(ReadOnlySpan<char> segment)
    {
        while (!segment.IsEmpty)
        {
            var delimiterIndex = segment.IndexOfAny(TokenDelimiters);
            ReadOnlySpan<char> token = delimiterIndex >= 0
                ? segment.Slice(0, delimiterIndex)
                : segment;

            if (!token.IsEmpty)
            {
                foreach (var category in Categories)
                {
                    if (token.Equals(category.AsSpan(), StringComparison.OrdinalIgnoreCase))
                    {
                        return category; // Return the canonical casing from our list
                    }
                }
            }

            segment = delimiterIndex >= 0
                ? segment.Slice(delimiterIndex + 1)
                : ReadOnlySpan<char>.Empty;
        }

        return null;
    }
}
