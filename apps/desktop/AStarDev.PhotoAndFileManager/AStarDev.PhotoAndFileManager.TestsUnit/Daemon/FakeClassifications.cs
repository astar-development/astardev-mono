using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification.Copying;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Daemon;

/// <summary>The daemon's terms and user tags in memory, answering <see cref="GetClassificationTerms"/> and <see cref="ListUserFileTags"/> as the daemon does.</summary>
internal sealed class FakeClassifications
{
    public List<ClassificationCategoryView> Categories { get; } = [];

    public List<ClassificationTermView> Terms { get; } = [];

    public List<UserFileTagView> Tags { get; } = [];

    /// <summary>The most tags one page holds.</summary>
    public int TagsPerPage { get; set; } = 8000;

    /// <summary>Answers a query before it is served; <see langword="null"/> serves it.</summary>
    public Func<object, IpcError?> Refuse { get; set; } = _ => null;

    /// <summary>Every query asked, oldest first.</summary>
    public List<object> Asked { get; } = [];

    /// <summary>What a daemon that only syncs answers.</summary>
    public static IpcError? NotHandled(object query) => new HandlerFailed($"No handler is mapped for '{query.GetType().Name}'.");

    public ClassificationTermView AddTerm(string category, string text, string source = "User", bool ignored = false)
    {
        var held = Categories.Find(candidate => candidate.Name == category);
        if (held is null) Categories.Add(held = new ClassificationCategoryView(Guid.NewGuid(), category));
        var term = new ClassificationTermView(Guid.NewGuid(), text, held.Id, source, ignored);
        Terms.Add(term);

        return term;
    }

    public Result<TResult, IpcError> Answer<TResult>(IQuery<TResult> query)
    {
        Asked.Add(query);
        if (Refuse(query) is { } refused) return new Fail<TResult, IpcError>(refused);

        object answer = query switch
        {
            GetClassificationTerms terms => new ClassificationTermsView([.. Categories], [.. Terms.Skip(terms.Skip).Take(terms.Take)], Terms.Count),
            ListUserFileTags tags => Page(tags),
            _ => throw new NotSupportedException(query.GetType().Name)
        };

        return new Ok<TResult, IpcError>((TResult)answer);
    }

    private UserFileTagsView Page(ListUserFileTags query)
    {
        var rest = Tags.OrderBy(Key, StringComparer.Ordinal).Where(tag => query.After is null || string.CompareOrdinal(Key(tag), Key(query.After)) > 0).ToList();
        var take = Math.Min(query.Take, TagsPerPage);

        return new UserFileTagsView([.. rest.Take(take)], rest.Count > take, query.After is null ? Tags.Count : null);
    }

    private static string Key(UserFileTagView tag) => $"{tag.ItemId}{tag.TermId}".ToUpperInvariant();
}
