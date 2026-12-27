using System.Globalization;
using System.Text;

namespace AStarDev.PhotoAndFileManager.Search;

/// <summary>Matches search text the way people type it: ignoring case and accents, so "malaga" finds "Málaga".</summary>
internal static class TextMatch
{
    /// <summary>Lower-cases the text and removes its accents.</summary>
    public static string Fold(string text)
    {
        if (Ascii.IsValid(text)) return text.ToLowerInvariant();

        var kept = new StringBuilder(text.Length);
        foreach (var character in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark) kept.Append(character);

        return kept.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    /// <summary>The folded words of the text, split at white space; none for blank text.</summary>
    public static string[] Words(string text) => Fold(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Whether every folded word appears in the value, in any order, taking each character literally.</summary>
    public static bool ContainsEveryWord(string value, string[] words)
    {
        var folded = Fold(value);

        return words.All(word => folded.Contains(word, StringComparison.Ordinal));
    }

    /// <summary>Whether the term holds the folded text: as whole words, so "red" matches "red car" but not "Fred", or anywhere when <paramref name="insideWords"/>.</summary>
    public static bool TermMatches(string term, string folded, bool insideWords)
    {
        var text = Fold(term);
        if (insideWords) return text.Contains(folded, StringComparison.Ordinal);

        for (var at = text.IndexOf(folded, StringComparison.Ordinal); at >= 0; at = text.IndexOf(folded, at + 1, StringComparison.Ordinal))
            if (!IsWordCharacter(text, at - 1) && !IsWordCharacter(text, at + folded.Length)) return true;

        return false;
    }

    private static bool IsWordCharacter(string text, int index) => index >= 0 && index < text.Length && char.IsLetterOrDigit(text[index]);
}
