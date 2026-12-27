using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification.Suggestions;
using AStarDev.PhotoAndFileManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Classification.Screen;

/// <summary>One suggested word.</summary>
/// <param name="Word">The word.</param>
/// <param name="Detail">How many files have it, and whether it looks like a first name.</param>
internal sealed record SuggestionRow(string Word, string Detail)
{
    /// <summary>Returns a redacted form, because the word can come from the user's file names.</summary>
    public override string ToString() => "SuggestionRow(redacted)";
}

/// <summary>
/// The Suggestions tab of the Classifications screen: words in file paths that are not terms yet, most common first. The user makes one a term or ignores it.
/// A scan reads every path, so its result is kept and shown a page at a time.
/// </summary>
/// <param name="suggestions">Finds the words and keeps the user's decisions.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats the counts.</param>
internal sealed partial class ClassificationSuggestionsViewModel(ClassificationSuggestions suggestions, LocalisationService localisation, CultureInfo culture) : ObservableObject
{
    /// <summary>How many words one page adds.</summary>
    public const int PageSize = 100;

    // The first Rows.Count of these are shown.
    private List<ClassificationSuggestion> found = [];

    /// <summary>Raised after a word became a term or was ignored.</summary>
    public event Action? Changed;

    /// <summary>The words shown, most common first.</summary>
    public ObservableCollection<SuggestionRow> Rows { get; } = [];

    /// <summary>The category a word goes into; the user must choose one first.</summary>
    [ObservableProperty]
    public partial Category? Category { get; set; }

    /// <summary>Whether the scan found more words than are shown.</summary>
    public bool HasMore => Rows.Count < found.Count;

    /// <summary>How many words are shown out of how many were found; empty when none were.</summary>
    public string SummaryText => found.Count == 0 ? string.Empty : localisation.Format(ClassificationsText.SuggestionsSummary, ("shown", Number(Rows.Count)), ("total", Number(found.Count)));

    /// <summary>That a scan is under way or found nothing, or why the last scan or change failed; empty otherwise.</summary>
    [ObservableProperty]
    public partial string MessageText { get; private set; } = string.Empty;

    /// <summary>Scans every path again; starting another scan cancels the one under way. A failure keeps the words shown.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        MessageText = localisation.Get(ClassificationsText.SuggestionsScanning);
        try
        {
            // Reading and counting block the thread they run on.
            var scan = await Task.Run(() => suggestions.FindAsync(cancellationToken), cancellationToken);
            if (cancellationToken.IsCancellationRequested) return;

            _ = scan.Tap(words =>
            {
                found = [.. words];
                Rows.Clear();
                MessageText = found.Count == 0 ? localisation.Get(ClassificationsText.SuggestionsEmpty) : string.Empty;
                LoadMore();
            }, error => MessageText = localisation.Describe(error));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A newer scan took over.
        }
    }

    /// <summary>Shows the next page of the words found.</summary>
    [RelayCommand]
    private void LoadMore()
    {
        foreach (var word in found.Skip(Rows.Count).Take(PageSize).ToList())
        {
            Rows.Add(new SuggestionRow(word.Word, localisation.Format(word.Hint == SuggestionHint.FirstName ? ClassificationsText.SuggestionFirstName : ClassificationsText.SuggestionDetail, ("count", Number(word.FileCount)))));
        }

        NotifyCounts();
    }

    /// <summary>Makes the word an active term of <see cref="Category"/>.</summary>
    [RelayCommand]
    private Task PromoteAsync(SuggestionRow row, CancellationToken cancellationToken) => DecideAsync(row, suggestions.PromoteAsync, cancellationToken);

    /// <summary>Keeps the word as an ignored term, so it is never suggested again.</summary>
    [RelayCommand]
    private Task IgnoreAsync(SuggestionRow row, CancellationToken cancellationToken) => DecideAsync(row, suggestions.IgnoreAsync, cancellationToken);

    private async Task DecideAsync(SuggestionRow row, Func<string, Guid, CancellationToken, Task<Result<Term, ClassificationError>>> decide, CancellationToken cancellationToken)
    {
        if (Category is not { } category)
        {
            MessageText = localisation.Get(ClassificationsText.SuggestionsChooseCategory);

            return;
        }

        _ = (await Task.Run(() => decide(row.Word, category.Id, cancellationToken), cancellationToken)).Tap(term =>
        {
            _ = found.RemoveAll(word => word.Word == row.Word);
            if (Rows.FirstOrDefault(shown => shown.Word == row.Word) is { } decided) _ = Rows.Remove(decided);
            MessageText = string.Empty;
            NotifyCounts();
            // A scan under way may have read the terms before this one was stored.
            if (RefreshCommand.IsRunning) RefreshCommand.Execute(null);
            Changed?.Invoke();
        }, error => MessageText = localisation.Describe(error));
    }

    private void NotifyCounts()
    {
        OnPropertyChanged(nameof(HasMore));
        OnPropertyChanged(nameof(SummaryText));
    }

    private string Number(int count) => count.ToString("N0", culture);
}
