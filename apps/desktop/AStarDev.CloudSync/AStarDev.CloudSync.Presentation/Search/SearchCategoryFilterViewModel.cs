using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation;
using AStarDev.CloudSync.Presentation.Localisation;

namespace AStarDev.CloudSync.Presentation.Search;

/// <summary>One category's dropdown of terms. A file matches any ticked term of one dropdown, and must match every dropdown with a ticked term.</summary>
internal sealed class SearchCategoryFilterViewModel : ViewModelBase
{
    private readonly string name;
    private readonly Func<string, int, string> describe;

    private SearchCategoryFilterViewModel(string name, IReadOnlyList<SearchTermChoiceViewModel> terms, Func<string, int, string> describe)
    {
        this.name = name;
        this.describe = describe;
        Terms = terms;
        foreach (var term in terms) term.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Header));
    }

    /// <summary>The terms to tick.</summary>
    public IReadOnlyList<SearchTermChoiceViewModel> Terms { get; }

    /// <summary>The closed dropdown's text: the category name and how many terms are ticked.</summary>
    public string Header => describe(name, Terms.Count(term => term.IsSelected));

    /// <summary>Builds one dropdown per category of the daemon's reply, keeping ticked the terms still listed.</summary>
    /// <param name="view">The categories and their terms.</param>
    /// <param name="selected">The terms ticked before.</param>
    /// <param name="culture">Formats the file counts.</param>
    /// <param name="describe">Words the closed dropdown from the category name and the count of ticked terms.</param>
    /// <returns>The dropdowns, in the reply's order.</returns>
    public static IEnumerable<SearchCategoryFilterViewModel> From(SearchCategoriesView view, IReadOnlySet<Guid> selected, ICultureService culture, Func<string, int, string> describe)
        => view.Categories.Select(category => new SearchCategoryFilterViewModel(category.Name,
            [.. category.Terms.Select(term => new SearchTermChoiceViewModel(term.Id, $"{term.Text} ({culture.FormatNumber(term.FileCount)})", selected.Contains(term.Id)))], describe));

    /// <summary>The ticked terms of every dropdown, in the order shown.</summary>
    /// <param name="categories">The dropdowns.</param>
    /// <returns>The term identities.</returns>
    public static List<Guid> SelectedTermIds(IEnumerable<SearchCategoryFilterViewModel> categories)
        => [.. categories.SelectMany(category => category.Terms).Where(term => term.IsSelected).Select(term => term.Id)];
}
