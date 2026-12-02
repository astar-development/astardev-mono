namespace AStarDev.CloudSync.Classification.Suggestions;

/// <summary>Answers whether a word is a first name. Used for suggestions only; a match must never assign a term.</summary>
internal interface IFirstNameList
{
    /// <summary>Checks a word against the first-name list, ignoring case and plural form.</summary>
    /// <param name="word">The word to look up; blank and multi-word text give false.</param>
    /// <returns>True when the word is a first name.</returns>
    bool Contains(string word);
}
