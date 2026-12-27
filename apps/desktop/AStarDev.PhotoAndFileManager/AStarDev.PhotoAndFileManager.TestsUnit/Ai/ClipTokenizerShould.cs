using AStarDev.PhotoAndFileManager.Ai;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Ai;

public sealed class ClipTokenizerShould : IDisposable
{
    private const int Start = 100;
    private const int End = 101;

    private readonly string folder = Directory.CreateTempSubdirectory("clip-tokenizer-").FullName;

    [Fact]
    public void merge_each_word_by_rank_and_wrap_it_in_the_start_and_end_tokens()
    {
        var tokenizer = Tokenizer(
            new() { ["c"] = 1, ["a"] = 2, ["t</w>"] = 3, ["ca"] = 4, ["cat</w>"] = 5, ["at</w>"] = 6, ["d"] = 7, ["o"] = 8, ["g</w>"] = 9 },
            ["c a", "ca t</w>", "a t</w>"]);

        tokenizer.Encode("Cat  dog").ShouldBe([Start, 5, 7, 8, 9, End]);
    }

    [Fact]
    public void prefer_the_better_ranked_merge()
    {
        var tokenizer = Tokenizer(new() { ["c"] = 1, ["a"] = 2, ["t</w>"] = 3, ["ca"] = 4, ["at</w>"] = 6 }, ["a t</w>", "c a"]);

        tokenizer.Encode("cat").ShouldBe([Start, 1, 6, End]);
    }

    [Fact]
    public void split_punctuation_and_numbers_from_words()
    {
        var tokenizer = Tokenizer(new() { ["a</w>"] = 1, ["1</w>"] = 2, ["2</w>"] = 3, ["!</w>"] = 4 }, []);

        tokenizer.Encode("a12!").ShouldBe([Start, 1, 2, 3, 4, End]);
    }

    [Fact]
    public void encode_bytes_beyond_ascii_as_clip_does()
    {
        // GPT-2's byte map leaves é's UTF-8 bytes C3 A9 as the characters Ã and ©.
        var tokenizer = Tokenizer(new() { ["Ã"] = 1, ["©</w>"] = 2 }, []);

        tokenizer.Encode("é").ShouldBe([Start, 1, 2, End]);
    }

    [Fact]
    public void stop_at_the_context_length_with_the_end_token_last()
    {
        var tokenizer = Tokenizer(new() { ["a</w>"] = 1 }, []);

        var ids = tokenizer.Encode(string.Join(' ', Enumerable.Repeat("a", 100)));

        ids.Length.ShouldBe(ClipTokenizer.ContextLength);
        (ids[0], ids[^1], ids[^2]).ShouldBe((Start, End, 1L));
    }

    public void Dispose() => Directory.Delete(folder, true);

    private ClipTokenizer Tokenizer(Dictionary<string, int> vocabulary, string[] merges)
    {
        vocabulary["<|startoftext|>"] = Start;
        vocabulary["<|endoftext|>"] = End;
        var vocabularyPath = Path.Combine(folder, "vocab.json");
        var mergesPath = Path.Combine(folder, "merges.txt");
        File.WriteAllText(vocabularyPath, System.Text.Json.JsonSerializer.Serialize(vocabulary));
        File.WriteAllLines(mergesPath, ["#version: 0.2", .. merges]);

        return ClipTokenizer.Load(vocabularyPath, mergesPath);
    }
}
