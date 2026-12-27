using System.Reflection;
using AStarDev.PhotoAndFileManager.Classification.Engine;

namespace AStarDev.PhotoAndFileManager.Classification.Suggestions;

/// <summary>The word lists shipped in the app, matched in any case and in singular or plural.</summary>
internal static class WordLists
{
    private static readonly Lazy<HashSet<string>> commonWords = new(() => Read("common-words.txt"));
    private static readonly Lazy<HashSet<string>> firstNames = new(() => Read("first-names.txt"));

    /// <summary>Whether <paramref name="word"/> is a common English word.</summary>
    public static bool IsCommon(string word) => Contains(commonWords.Value, word);

    /// <summary>Whether <paramref name="word"/> is a first name.</summary>
    public static bool IsFirstName(string word) => Contains(firstNames.Value, word);

    private static bool Contains(HashSet<string> list, string word) => ClassificationTokeniser.Tokenise(word) is [var token] && list.Contains(token);

    private static HashSet<string> Read(string name)
    {
        using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Classification/Lists/" + name)!);

        return [.. reader.ReadToEnd().Split('\n').Where(line => !line.StartsWith('#')).SelectMany(line => ClassificationTokeniser.Tokenise(line))];
    }
}
