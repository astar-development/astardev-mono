using System.Collections.Immutable;
using System.Reflection;
using AStarDev.CloudSync.Classification.Engine;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Classification.Suggestions;

/// <summary>Serves the common-word and first-name lists embedded as text files. Entries are folded with <see cref="ClassificationTokeniser"/> once, on first use, so lookups compare match keys on both sides. A list that cannot be read matches nothing.</summary>
/// <param name="assembly">The assembly holding the embedded list files.</param>
/// <param name="resourcePrefix">The manifest resource name prefix of the list files.</param>
internal sealed class EmbeddedWordLists(Assembly assembly, string resourcePrefix) : IKnownWordList, IFirstNameList
{
    private readonly Lazy<Option<ImmutableHashSet<string>>> knownWords = new(() => Load(assembly, resourcePrefix + "common-words.txt"), LazyThreadSafetyMode.ExecutionAndPublication);
    private readonly Lazy<Option<ImmutableHashSet<string>>> firstNames = new(() => Load(assembly, resourcePrefix + "first-names.txt"), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <inheritdoc />
    bool IKnownWordList.Contains(string word) => Lookup(knownWords, word);

    /// <inheritdoc />
    bool IFirstNameList.Contains(string word) => Lookup(firstNames, word);

    private static bool Lookup(Lazy<Option<ImmutableHashSet<string>>> list, string word)
    {
        var tokens = ClassificationTokeniser.Tokenise(word);

        return tokens.Count == 1 && list.Value.Match(entries => entries.Contains(tokens[0]), () => false);
    }

    private static Option<ImmutableHashSet<string>> Load(Assembly source, string resourceName)
        => Option.FromNullable(source.GetManifestResourceStream(resourceName)).Bind(stream => Try.Run(() => Read(stream)).Match(Option.Some, _ => Option.None<ImmutableHashSet<string>>()));

    private static ImmutableHashSet<string> Read(Stream stream)
    {
        using var reader = new StreamReader(stream);

        return [.. reader.ReadToEnd().Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#').SelectMany(line => ClassificationTokeniser.Tokenise(line))];
    }
}
