namespace AStarDev.CloudSync.Classification.Suggestions;

/// <summary>Answers whether a word is a common English word, so an unknown word can be judged as a possible proper word.</summary>
internal interface IKnownWordList
{
    /// <summary>Checks a word against the common-word list, ignoring case and plural form.</summary>
    /// <param name="word">The word to look up; blank and multi-word text give false.</param>
    /// <returns>True when the word is a common English word.</returns>
    bool Contains(string word);
}
