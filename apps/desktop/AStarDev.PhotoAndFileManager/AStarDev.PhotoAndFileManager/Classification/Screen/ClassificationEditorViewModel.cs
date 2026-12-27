using System.Collections.ObjectModel;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification.Engine;
using AStarDev.PhotoAndFileManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Classification.Screen;

/// <summary>The forms that add, rename and remove categories and add, edit, ignore and remove terms. A refused change keeps what was typed and says why.</summary>
/// <param name="store">Holds the categories and terms.</param>
/// <param name="localisation">The texts.</param>
internal sealed partial class ClassificationEditorViewModel(ClassificationStore store, LocalisationService localisation) : ObservableObject
{
    // The edit form as last filled in or saved; anything else in it was typed since.
    private (string Text, Guid? Category, bool Ignored) untouched = (string.Empty, null, false);

    /// <summary>Raised after a change was stored.</summary>
    public event Action? Changed;

    /// <summary>Every category, by name.</summary>
    public ObservableCollection<Category> Categories { get; } = [];

    /// <summary>The category to rename or remove.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedCategory))]
    public partial Category? SelectedCategory { get; set; }

    /// <summary>Whether a category is chosen to rename or remove.</summary>
    public bool HasSelectedCategory => SelectedCategory is not null;

    /// <summary>The name of the category to add.</summary>
    [ObservableProperty]
    public partial string NewCategoryName { get; set; } = string.Empty;

    /// <summary>The new name of <see cref="SelectedCategory"/>.</summary>
    [ObservableProperty]
    public partial string RenameText { get; set; } = string.Empty;

    /// <summary>The text of the term to add.</summary>
    [ObservableProperty]
    public partial string NewTermText { get; set; } = string.Empty;

    /// <summary>The category the term to add goes into.</summary>
    [ObservableProperty]
    public partial Category? NewTermCategory { get; set; }

    /// <summary>The term being edited; <see langword="null"/> when none is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedTerm))]
    public partial TermRow? SelectedTerm { get; private set; }

    /// <summary>Whether a term is being edited.</summary>
    public bool HasSelectedTerm => SelectedTerm is not null;

    /// <summary>The new text of <see cref="SelectedTerm"/>.</summary>
    [ObservableProperty]
    public partial string EditText { get; set; } = string.Empty;

    /// <summary>The category <see cref="SelectedTerm"/> moves to.</summary>
    [ObservableProperty]
    public partial Category? EditCategory { get; set; }

    /// <summary>Whether <see cref="SelectedTerm"/> is ignored, so it tags nothing.</summary>
    [ObservableProperty]
    public partial bool EditIgnored { get; set; }

    /// <summary>Why the last change was refused; empty after one that was stored.</summary>
    [ObservableProperty]
    public partial string MessageText { get; private set; } = string.Empty;

    /// <summary>Shows these categories, keeping the choices still listed and any new name being typed.</summary>
    public void ShowCategories(IReadOnlyList<Category> categories)
    {
        if (Categories.SequenceEqual(categories)) return;

        var (selected, rename, added, edited) = (SelectedCategory?.Id, RenameText, NewTermCategory?.Id, EditCategory?.Id);
        Categories.Clear();
        foreach (var category in categories) Categories.Add(category);

        SelectedCategory = categories.FirstOrDefault(category => category.Id == selected);
        if (SelectedCategory is not null) RenameText = rename;
        NewTermCategory = categories.FirstOrDefault(category => category.Id == added) ?? categories.FirstOrDefault();
        EditCategory = categories.FirstOrDefault(category => category.Id == edited);
    }

    private (string Text, Guid? Category, bool Ignored) Form => (EditText, EditCategory?.Id, EditIgnored);

    /// <summary>Starts the edit form from a term, or clears it. The same term again keeps what was typed and not saved.</summary>
    /// <param name="term">The term chosen in the list.</param>
    public void ShowTerm(TermRow? term)
    {
        var typed = SelectedTerm?.Id == term?.Id && Form != untouched;
        SelectedTerm = term;
        if (typed) return;

        EditText = term?.Text ?? string.Empty;
        EditIgnored = term?.Ignored ?? false;
        EditCategory = Categories.FirstOrDefault(category => category.Id == term?.CategoryId);
        untouched = Form;
    }

    partial void OnSelectedCategoryChanged(Category? value) => RenameText = value?.Name ?? string.Empty;

    [RelayCommand]
    private Task AddCategoryAsync(CancellationToken cancellationToken)
    {
        var typed = NewCategoryName;

        return NamedAsync(typed, name => store.AddCategoryAsync(new Category(Guid.NewGuid(), name), cancellationToken), () =>
        {
            // The next name may have been typed meanwhile.
            if (NewCategoryName == typed) NewCategoryName = string.Empty;
        }, cancellationToken);
    }

    [RelayCommand]
    private Task RenameCategoryAsync(CancellationToken cancellationToken)
        => SelectedCategory is { } category ? NamedAsync(RenameText, name => store.RenameCategoryAsync(category.Id, name, cancellationToken), () => { }, cancellationToken) : Task.CompletedTask;

    [RelayCommand]
    private Task RemoveCategoryAsync(CancellationToken cancellationToken)
        => SelectedCategory is { } category ? ApplyAsync(() => store.RemoveCategoryAsync(category.Id, cancellationToken), () => { }, cancellationToken) : Task.CompletedTask;

    [RelayCommand]
    private Task AddTermAsync(CancellationToken cancellationToken)
    {
        var text = NewTermText;

        return InCategoryAsync(NewTermCategory, category => ClassificationText.NormaliseTerm(text) is Option<string>.Some normalised
            ? store.AddTermAsync(new Term(Guid.NewGuid(), normalised.Value, category, TermSource.User, TermStatus.Active), cancellationToken)
            : Task.FromResult<Result<Unit, ClassificationError>>(new ClassificationError(ClassificationFailure.TermTextEmpty)), () =>
        {
            if (NewTermText == text) NewTermText = string.Empty;
        }, cancellationToken);
    }

    [RelayCommand]
    private Task SaveTermAsync(CancellationToken cancellationToken)
    {
        var saved = Form;

        return SelectedTerm is { } term ? InCategoryAsync(EditCategory, category => store.EditTermAsync(term.Id, saved.Text, category, saved.Ignored, cancellationToken), () =>
        {
            if (SelectedTerm?.Id == term.Id) untouched = saved;
        }, cancellationToken) : Task.CompletedTask;
    }

    [RelayCommand]
    private Task RemoveTermAsync(CancellationToken cancellationToken)
        => SelectedTerm is { } term ? ApplyAsync(() => store.RemoveTermAsync(term.Id, cancellationToken), () => { }, cancellationToken) : Task.CompletedTask;

    private Task NamedAsync(string typed, Func<string, Task<Result<Unit, ClassificationError>>> change, Action onStored, CancellationToken cancellationToken)
        => ApplyAsync(() => typed.Trim() is { Length: > 0 } name ? change(name) : Task.FromResult<Result<Unit, ClassificationError>>(new ClassificationError(ClassificationFailure.CategoryNameEmpty)), onStored, cancellationToken);

    private Task InCategoryAsync(Category? category, Func<Guid, Task<Result<Unit, ClassificationError>>> change, Action onStored, CancellationToken cancellationToken)
    {
        if (category is not null) return ApplyAsync(() => change(category.Id), onStored, cancellationToken);

        MessageText = localisation.Get(ClassificationsText.SuggestionsChooseCategory);

        return Task.CompletedTask;
    }

    // SQLite blocks its thread, and a term on every file takes a while to remove.
    private async Task ApplyAsync(Func<Task<Result<Unit, ClassificationError>>> change, Action onStored, CancellationToken cancellationToken)
        => _ = (await Task.Run(change, cancellationToken)).Tap(_ =>
        {
            MessageText = string.Empty;
            onStored();
            Changed?.Invoke();
        }, error => MessageText = localisation.Describe(error));
}
