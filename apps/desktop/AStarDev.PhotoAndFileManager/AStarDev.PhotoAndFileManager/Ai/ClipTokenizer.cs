using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AStarDev.PhotoAndFileManager.Ai;

/// <summary>
/// CLIP's byte-level BPE tokenizer: lower-cases the text, splits it into words, merges each word's bytes by rank and wraps the ids in the start and end tokens.
/// It reads the vocabulary and merges CLIP was trained with; it skips CLIP's ftfy and HTML clean-up, which only matters for broken text.
/// </summary>
internal sealed partial class ClipTokenizer
{
    /// <summary>The most tokens CLIP's text encoder takes, start and end included.</summary>
    public const int ContextLength = 77;

    private const string EndOfWord = "</w>";

    private static readonly string[] ByteToUnicode = BuildByteToUnicode();

    private readonly Dictionary<string, int> vocabulary;
    private readonly Dictionary<(string, string), int> ranks;
    private readonly Dictionary<string, int[]> cache = new(StringComparer.Ordinal);
    private readonly Lock gate = new();
    private readonly int start;
    private readonly int end;

    private ClipTokenizer(Dictionary<string, int> vocabulary, Dictionary<(string, string), int> ranks)
        => (this.vocabulary, this.ranks, start, end) = (vocabulary, ranks, vocabulary["<|startoftext|>"], vocabulary["<|endoftext|>"]);

    /// <summary>Reads the tokenizer from CLIP's <c>vocab.json</c> and <c>merges.txt</c>.</summary>
    /// <param name="vocabularyPath">The vocabulary: token to id.</param>
    /// <param name="mergesPath">The merges, best first, after a <c>#version</c> line.</param>
    public static ClipTokenizer Load(string vocabularyPath, string mergesPath)
    {
        using var vocabularyFile = File.OpenRead(vocabularyPath);
        var vocabulary = JsonSerializer.Deserialize<Dictionary<string, int>>(vocabularyFile) ?? throw new InvalidDataException("The CLIP vocabulary is empty.");
        var ranks = new Dictionary<(string, string), int>();
        foreach (var line in File.ReadLines(mergesPath).Where(line => line.Length > 0 && !line.StartsWith("#version", StringComparison.Ordinal)))
        {
            var pair = line.Split(' ');
            _ = ranks.TryAdd((pair[0], pair[1]), ranks.Count);
        }

        return new ClipTokenizer(vocabulary, ranks);
    }

    /// <summary>The token ids of <paramref name="text"/>, from the start token to the end token, at most <see cref="ContextLength"/> of them.</summary>
    public long[] Encode(string text)
    {
        var ids = new List<long>(ContextLength) { start };
        foreach (Match word in Words().Matches(WhiteSpace().Replace(text, " ").Trim().ToLowerInvariant()))
        {
            ids.AddRange(Bpe(word.Value).Select(id => (long)id));
        }

        if (ids.Count > ContextLength - 1) ids.RemoveRange(ContextLength - 1, ids.Count - (ContextLength - 1));
        ids.Add(end);

        return [.. ids];
    }

    // GPT-2's map from each byte to a printable character, so byte-level tokens are text.
    private static string[] BuildByteToUnicode()
    {
        var printable = Enumerable.Range('!', '~' - '!' + 1).Concat(Enumerable.Range('¡', '¬' - '¡' + 1)).Concat(Enumerable.Range('®', 'ÿ' - '®' + 1)).ToHashSet();
        var map = new string[256];
        var next = 256;
        for (var value = 0; value < 256; value++) map[value] = char.ConvertFromUtf32(printable.Contains(value) ? value : next++);

        return map;
    }

    [GeneratedRegex(@"<\|startoftext\|>|<\|endoftext\|>|'s|'t|'re|'ve|'m|'ll|'d|[\p{L}]+|[\p{N}]|[^\s\p{L}\p{N}]+", RegexOptions.IgnoreCase)]
    private static partial Regex Words();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();

    private int[] Bpe(string word)
    {
        lock (gate)
        {
            if (cache.TryGetValue(word, out var cached)) return cached;
        }

        var parts = Encoding.UTF8.GetBytes(word).Select(value => ByteToUnicode[value]).ToList();
        parts[^1] += EndOfWord;
        while (parts.Count > 1)
        {
            var best = -1;
            var bestRank = int.MaxValue;
            for (var index = 0; index < parts.Count - 1; index++)
            {
                if (ranks.TryGetValue((parts[index], parts[index + 1]), out var rank) && rank < bestRank) (best, bestRank) = (index, rank);
            }

            if (best < 0) break;

            var (first, second) = (parts[best], parts[best + 1]);
            var merged = new List<string>(parts.Count);
            for (var index = 0; index < parts.Count; index++)
            {
                if (index < parts.Count - 1 && parts[index] == first && parts[index + 1] == second)
                {
                    merged.Add(first + second);
                    index++;
                }
                else
                {
                    merged.Add(parts[index]);
                }
            }

            parts = merged;
        }

        int[] ids = [.. parts.Select(part => vocabulary.TryGetValue(part, out var id) ? id : end)];
        lock (gate) cache[word] = ids;

        return ids;
    }
}
