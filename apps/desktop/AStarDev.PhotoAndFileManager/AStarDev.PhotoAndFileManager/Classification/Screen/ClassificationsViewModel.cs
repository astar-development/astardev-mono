using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Classification.Screen;

/// <summary>What the terms are ordered by.</summary>
internal enum TermOrder
{
    /// <summary>The term's text.</summary>
    Term,

    /// <summary>The category's name, then the term.</summary>
    Category,

    /// <summary>The number of files, then the term.</summary>
    Files
}

/// <summary>
/// The Classifications screen: every term with its category, source and file count, and the files of the chosen term, each a page at a time.
/// Counting the files of every term takes over a second on a large library, so the terms are read once and then filtered and ordered in memory until something changes.
/// </summary>
/// <param name="store">Holds the categories, terms and tags.</param>
/// <param name="editor">The forms that change categories and terms.</param>
/// <param name="suggestions">The words that could become terms.</param>
/// <param name="reclassify">Classifies every file again.</param>
/// <param name="transfer">Exports and imports the vocabulary.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Orders the terms and formats the counts.</param>
/// <param name="copy">The copy of CloudSync's terms; nothing else is shown until the photo and file manager holds the terms itself.</param>
/// <param name="pageSize">How many terms or files one page holds.</param>
internal sealed partial class ClassificationsViewModel(
    ClassificationStore store,
    ClassificationEditorViewModel editor,
    ClassificationSuggestionsViewModel suggestions,
    ClassificationReclassifyViewModel reclassify,
    ClassificationTransferViewModel transfer,
    LocalisationService localisation,
    CultureInfo culture,
    ClassificationCopyViewModel copy,
    int pageSize = 200) : ObservableObject
{
    // Reads take no token: starting a command again would cancel the one before, which then throws on the UI thread. The counters drop a stale result instead.
    private List<Entry> entries = [];
    private List<Entry> matching = [];
    private Task refreshing = Task.CompletedTask;
    private bool readAgain;
    private bool loaded;
    private int shows;
    private int fileReads;
    private bool showing;
    private bool following;
    private bool waiting;
    private TermRow? selectedTerm;
    // Whose files and edit form are shown; stays when a filter or the order takes its row off the list.
    private TermRow? chosen;

    /// <summary>The copy of CloudSync's terms.</summary>
    public ClassificationCopyViewModel Copy { get; } = copy;

    /// <summary>The forms that change categories and terms.</summary>
    public ClassificationEditorViewModel Editor { get; } = editor;

    /// <summary>The words that could become terms.</summary>
    public ClassificationSuggestionsViewModel Suggestions { get; } = suggestions;

    /// <summary>Classifies every file again.</summary>
    public ClassificationReclassifyViewModel Reclassify { get; } = reclassify;

    /// <summary>Exports and imports the vocabulary.</summary>
    public ClassificationTransferViewModel Transfer { get; } = transfer;

    /// <summary>Whether the suggestions are shown in place of the terms. Showing them starts a scan, which reads the path of every file.</summary>
    [ObservableProperty]
    public partial bool ShowsSuggestions { get; set; }

    /// <summary>The terms shown so far, in the chosen order.</summary>
    public ObservableCollection<TermRow> Terms { get; } = [];

    /// <summary>The files of <see cref="SelectedTerm"/> shown so far.</summary>
    public ObservableCollection<TermFile> Files { get; } = [];

    /// <summary>Only terms whose text or category holds this are shown, ignoring case and accents.</summary>
    [ObservableProperty]
    public partial string Filter { get; set; } = string.Empty;

    /// <summary>What the terms are ordered by.</summary>
    [ObservableProperty]
    public partial TermOrder Order { get; private set; }

    /// <summary>Whether the order is reversed.</summary>
    [ObservableProperty]
    public partial bool Descending { get; private set; }

    /// <summary>How many terms are shown of those that match; empty before the first read.</summary>
    [ObservableProperty]
    public partial string TermsSummary { get; private set; } = string.Empty;

    /// <summary>Whether more terms match than are shown.</summary>
    [ObservableProperty]
    public partial bool HasMoreTerms { get; private set; }

    /// <summary>That the terms are being read, that none match, or why they could not be read.</summary>
    [ObservableProperty]
    public partial string MessageText { get; private set; } = string.Empty;

    /// <summary>Whose files are listed; empty when no term is chosen.</summary>
    [ObservableProperty]
    public partial string FilesHeading { get; private set; } = string.Empty;

    /// <summary>How many files are shown of those that have the term; asks for a term when none is chosen, and says why when they could not be read.</summary>
    [ObservableProperty]
    public partial string FilesSummary { get; private set; } = localisation.Get(ClassificationsText.FilesNone);

    /// <summary>Whether more files have the term than are shown.</summary>
    [ObservableProperty]
    public partial bool HasMoreFiles { get; private set; }

    /// <summary>The row chosen in the list; <see langword="null"/> also while the filter hides the chosen term, whose files and edit form stay.</summary>
    public TermRow? SelectedTerm
    {
        get => selectedTerm;
        set
        {
            // The list drops its selection while its rows are replaced.
            if (!showing && SetProperty(ref selectedTerm, value)) Choose(value);
        }
    }

    partial void OnShowsSuggestionsChanged(bool value)
    {
        if (value) Suggestions.RefreshCommand.Execute(null);
    }

    /// <summary>Reads everything the screen shows, each time it is opened.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task OpenAsync()
    {
        if (!Copy.IsReady)
        {
            OpenOnceReady();
            return;
        }

        Follow();
        await Task.WhenAll(RefreshAsync(), Reclassify.LoadStatusCommand.ExecuteAsync(null), ShowsSuggestions ? Suggestions.RefreshCommand.ExecuteAsync(null) : Task.CompletedTask);
    }

    private void OpenOnceReady()
    {
        if (waiting) return;

        waiting = true;
        Copy.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(ClassificationCopyViewModel.IsReady)) OpenCommand.Execute(null);
        };
    }

    // Each of these changes the terms or their file counts.
    private void Follow()
    {
        if (following) return;

        following = true;
        Editor.Changed += Reread;
        Suggestions.Changed += Reread;
        Reclassify.Finished += Reread;
        Transfer.Changed += () =>
        {
            Reread();
            if (ShowsSuggestions) Suggestions.RefreshCommand.Execute(null);
        };

        void Reread() => RefreshCommand.Execute(null);
    }

    partial void OnFilterChanged(string value) => ShowCommand.Execute(null);

    /// <summary>Reads the categories, terms and file counts again, keeping the filter, the order, the pages shown and the chosen term. Asked for during a read, it reads once more afterwards.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RefreshAsync()
    {
        readAgain = true;

        return refreshing.IsCompleted ? refreshing = ReadWhileAskedAsync() : refreshing;
    }

    private async Task ReadWhileAskedAsync()
    {
        while (readAgain)
        {
            readAgain = false;
            await ReadAndShowAsync();
        }
    }

    private async Task ReadAndShowAsync()
    {
        if (entries.Count == 0) MessageText = localisation.Get(ClassificationsText.Loading);
        // SQLite blocks its thread.
        var read = await Task.Run(ReadAsync);
        if (read is Fail<(IReadOnlyList<Category> Categories, List<Entry> Entries), ClassificationError> failed)
        {
            MessageText = localisation.Describe(failed.Error);
            return;
        }

        var (categories, found) = ((Ok<(IReadOnlyList<Category> Categories, List<Entry> Entries), ClassificationError>)read).Value;
        (entries, loaded) = (found, true);
        var category = Suggestions.Category?.Id;
        Editor.ShowCategories(categories);
        Suggestions.Category = Editor.Categories.FirstOrDefault(listed => listed.Id == category);
        // A term that is gone clears the form; one that changed shows how it is now.
        if (chosen is { } old) Choose(entries.Where(entry => entry.Term.Id == old.Id).Select(Row).FirstOrDefault());
        await ShowAsync(Math.Max(pageSize, Terms.Count));
    }

    /// <summary>Orders by this column, or reverses the order when it already does.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task OrderByAsync(TermOrder order)
    {
        Descending = order == Order && !Descending;
        Order = order;

        return ShowAsync(pageSize);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ShowAsync() => ShowAsync(pageSize);

    [RelayCommand]
    private void ShowMoreTerms()
    {
        ShowTerms(Terms.Count + pageSize);
        Reselect();
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ReloadFilesAsync()
    {
        fileReads++;
        Files.Clear();
        HasMoreFiles = false;
        FilesSummary = chosen is null ? localisation.Get(ClassificationsText.FilesNone) : string.Empty;

        return ShowMoreFilesAsync();
    }

    [RelayCommand]
    private async Task ShowMoreFilesAsync()
    {
        if (chosen is not { } term) return;

        var (started, skip) = (fileReads, Files.Count);
        var read = await Task.Run(() => store.FilesOfTermAsync(term.Id, skip, pageSize, CancellationToken.None));
        if (started != fileReads) return;

        _ = read.Tap(page =>
        {
            foreach (var file in page.Files) Files.Add(file);
            HasMoreFiles = page.Files.Count > 0 && Files.Count < page.Total;
            FilesSummary = page.Total == 0 ? localisation.Get(ClassificationsText.FilesEmpty) : Summary(ClassificationsText.FilesSummary, Files.Count, page.Total);
        }, error => FilesSummary = localisation.Describe(error));
    }

    private Task<Result<(IReadOnlyList<Category> Categories, List<Entry> Entries), ClassificationError>> ReadAsync()
        => store.CategoriesAsync(CancellationToken.None).BindAsync(categories => store.TermsAsync(CancellationToken.None).BindAsync(async Task<Result<(IReadOnlyList<Category>, List<Entry>), ClassificationError>> (terms) =>
        {
            var names = categories.ToDictionary(category => category.Id, category => category.Name);

            return (await store.FileCountsAsync(CancellationToken.None))
                .Map(counts => (categories, terms.Select(term => new Entry(term, names.GetValueOrDefault(term.CategoryId, string.Empty), counts.GetValueOrDefault(term.Id))).ToList()));
        }));

    private async Task ShowAsync(int count)
    {
        var started = ++shows;
        var (all, filter, order, descending) = (entries, Filter.Trim(), Order, Descending);
        // Comparing tens of thousands of terms by the rules of a language takes longer than a frame.
        var found = await Task.Run(() => Find(all, filter, order, descending));
        if (started != shows) return;

        matching = found;
        showing = true;
        Terms.Clear();
        ShowTerms(count);
        showing = false;
        if (loaded) MessageText = matching.Count == 0 ? localisation.Get(ClassificationsText.Empty) : string.Empty;
        Reselect();
    }

    // The binding skips a row it already sent, even though the list has dropped it, so the list gets the new row object.
    private void Reselect()
    {
        selectedTerm = Terms.FirstOrDefault(row => row.Id == chosen?.Id);
        OnPropertyChanged(nameof(SelectedTerm));
    }

    private void Choose(TermRow? term)
    {
        var same = term == chosen;
        chosen = term;
        Editor.ShowTerm(term);
        if (same) return;

        FilesHeading = term is null ? string.Empty : localisation.Format(ClassificationsText.FilesHeading, ("text", term.Text));
        ReloadFilesCommand.Execute(null);
    }

    private List<Entry> Find(List<Entry> all, string filter, TermOrder order, bool descending)
    {
        var compare = StringComparer.Create(culture, ignoreCase: true);
        bool Holds(string text) => culture.CompareInfo.IndexOf(text, filter, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
        var found = filter.Length == 0 ? all : all.Where(entry => Holds(entry.Term.Text) || Holds(entry.Category));
        var ordered = (order switch
        {
            TermOrder.Category => found.OrderBy(entry => entry.Category, compare).ThenBy(entry => entry.Term.Text, compare),
            TermOrder.Files => found.OrderBy(entry => entry.Files).ThenBy(entry => entry.Term.Text, compare),
            _ => found.OrderBy(entry => entry.Term.Text, compare)
        }).ToList();
        if (descending) ordered.Reverse();

        return ordered;
    }

    private void ShowTerms(int count)
    {
        foreach (var entry in matching.Take(count).Skip(Terms.Count)) Terms.Add(Row(entry));
        HasMoreTerms = Terms.Count < matching.Count;
        TermsSummary = Summary(ClassificationsText.TermsSummary, Terms.Count, matching.Count);
    }

    private TermRow Row(Entry entry)
    {
        var term = entry.Term;
        var ignored = term.Status == TermStatus.Ignored;
        var source = localisation.Get(term.Source switch
        {
            TermSource.Seed => ClassificationsText.SourceSeed,
            TermSource.User => ClassificationsText.SourceUser,
            TermSource.Auto => ClassificationsText.SourceAuto,
            TermSource.Suggested => ClassificationsText.SourceSuggested,
            _ => ClassificationsText.SourceExternal
        });

        return new TermRow(term.Id, term.Text, term.CategoryId, ignored, ignored ? localisation.Format(ClassificationsText.TermIgnored, ("text", term.Text)) : term.Text,
            localisation.Format(ClassificationsText.TermDetail, ("category", entry.Category), ("source", source), ("count", Number(entry.Files))));
    }

    private string Summary(LocalisationKey key, int shown, int total) => localisation.Format(key, ("shown", Number(shown)), ("total", Number(total)));

    private string Number(int value) => value.ToString("N0", culture);

    private sealed record Entry(Term Term, string Category, int Files);
}
