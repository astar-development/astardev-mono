using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>
/// Reads the categories, terms and user tags left from when CloudSync classified files, so the photo and file manager can copy them once. Nothing here writes them; only the user deletes them, by hand.
/// Failure is a <see cref="StoreError"/> value, never an exception; cancellation propagates as <see cref="OperationCanceledException"/>.
/// </summary>
public interface IKeptClassificationStore
{
    /// <summary>Reads every category and one page of the terms, in id order.</summary>
    /// <param name="skip">How many terms the pages before held.</param>
    /// <param name="take">The most terms to return, at least one.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The page; none when the tables are gone or never held a category. Fails only with <see cref="StorageFailed"/>, also when only some of the tables are gone.</returns>
    Task<Result<Option<KeptTermsPage>, StoreError>> ListTermsAsync(int skip, int take, CancellationToken cancellationToken);

    /// <summary>Reads one page of the user tags in item then term id order, of the files <see cref="IImageFileStore"/> can list.</summary>
    /// <param name="after">The last tag of the previous page; none for the first.</param>
    /// <param name="take">The most tags to return, at least one.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The page; none and failure are as for <see cref="ListTermsAsync"/>.</returns>
    Task<Result<Option<KeptTagsPage>, StoreError>> ListUserTagsAsync(Option<KeptTag> after, int take, CancellationToken cancellationToken);
}
