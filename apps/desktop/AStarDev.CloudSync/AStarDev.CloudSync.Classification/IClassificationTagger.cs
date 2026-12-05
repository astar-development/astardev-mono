using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Classification;

/// <summary>Finds or adds the terms behind tags that another program attaches to files.</summary>
public interface IClassificationTagger
{
    /// <summary>
    /// Finds each tag's category by name, ignoring case, adding it when none has the name, and its term by normalised text in that category, adding an active <see cref="TermSource.External"/> term when none has the text.
    /// A stored term is never changed, whatever its source or status, and an ignored one is never returned, so it is neither linked nor re-activated.
    /// </summary>
    /// <param name="tags">The tags; a tag with a blank text or category name is skipped.</param>
    /// <param name="cancellationToken">Cancels the call; categories and terms already added stay.</param>
    /// <returns>The active term of every tag that has one; a tag that was skipped or whose term is ignored is absent. Fails with <see cref="StorageFailed"/>.</returns>
    Task<Result<IReadOnlyDictionary<ExternalTag, TermId>, ClassificationError>> FindOrAddExternalAsync(IReadOnlyCollection<ExternalTag> tags, CancellationToken cancellationToken);
}
