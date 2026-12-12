namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class TextMatchShould
{
    [Theory]
    [InlineData("Spain beach 2019.jpg", "beach spain", true)]
    [InlineData("beach.jpg", "beach spain", false)]
    [InlineData("Málaga.jpg", "malaga", true)]
    [InlineData("malaga.jpg", "MÁLAGA", true)]
    [InlineData("ÉTÉ.jpg", "été", true)]
    [InlineData("100% done.txt", "100%", true)]
    [InlineData("1000 done.txt", "100%", false)]
    [InlineData("a_b.txt", "a_b", true)]
    [InlineData("axb.txt", "a_b", false)]
    [InlineData("anything", "   ", true)]
    public void match_when_every_word_appears_in_any_order_ignoring_case_and_accents(string value, string text, bool expected)
        => TextMatch.ContainsEveryWord(value, TextMatch.Words(text)).ShouldBe(expected);

    [Theory]
    [InlineData("red", "red", false, true)]
    [InlineData("Red car", "RED", false, true)]
    [InlineData("Fred", "red", false, false)]
    [InlineData("bored", "red", false, false)]
    [InlineData("red-eye", "red", false, true)]
    [InlineData("big red car", "red car", false, true)]
    [InlineData("Fred", "red", true, true)]
    [InlineData("Storm", "STOR", true, true)]
    [InlineData("été", "ete", false, true)]
    public void match_a_term_on_whole_words_unless_asked_to_match_inside_words(string term, string text, bool insideWords, bool expected)
        => TextMatch.TermMatches(term, TextMatch.Fold(text), insideWords).ShouldBe(expected);
}
