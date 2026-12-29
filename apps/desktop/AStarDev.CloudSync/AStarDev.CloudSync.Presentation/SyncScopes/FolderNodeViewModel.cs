using System.Collections.ObjectModel;
using AStarDev.CloudSync.Presentation;
using AStarDev.CloudSync.Presentation.Application;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.Presentation.SyncScopes;

/// <summary>One row of the folder tree: a remote folder or file, a loading placeholder or an error message.</summary>
public sealed partial class FolderNodeViewModel : ViewModelBase
{
    private readonly FolderTreeViewModel? owner;
    private readonly ObservableCollection<FolderNodeViewModel> level;
    private readonly FolderNodeViewModel? parent;
    private bool loaded;

    internal FolderNodeViewModel(FolderRowKind kind, string id, string text, FolderTreeViewModel? owner, FolderNodeViewModel? parent = null)
        : this(kind, id, text, owner, [], parent)
    {
    }

    private FolderNodeViewModel(FolderRowKind kind, string id, string text, FolderTreeViewModel? owner, ObservableCollection<FolderNodeViewModel> level, FolderNodeViewModel? parent)
    {
        this.level = level;
        this.parent = parent;
        Kind = kind;
        Id = id;
        Text = text;
        Path = parent is null ? text : $"{parent.Path}/{text}";
        this.owner = owner;
        if (kind == FolderRowKind.Folder) Children.Add(Loading());
    }

    /// <summary>Whether this row is a folder, a loading placeholder, an error message or the row that lists more folders.</summary>
    public FolderRowKind Kind { get; }

    /// <summary>The provider's id for the folder or file. For a more row, the id of the folder whose subfolders it lists, empty at the top of the drive. Empty for loading and error rows.</summary>
    public string Id { get; }

    /// <summary>The folder's or file's name, or the text of a loading, error or more row.</summary>
    public string Text { get; }

    /// <summary>The drive-relative folder path used to resolve inherited selections.</summary>
    internal string Path { get; }

    /// <summary>The rows below this one. A folder holds a single loading row until it has been expanded; loading and error rows have none.</summary>
    public ObservableCollection<FolderNodeViewModel> Children { get; } = [];

    /// <summary>Two-way bound to the tree item. Setting it to <see langword="true"/> lists the folder's subfolders the first time, and again after a failed listing.</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>True for the row that lists more folders, so the view shows it as a button.</summary>
    public bool IsMore => Kind == FolderRowKind.More;

    /// <summary>True for a row that stands for something in the drive, a folder or a file.</summary>
    public bool IsItem => Kind is FolderRowKind.Folder or FolderRowKind.File;

    /// <summary>True for a folder or file row of a tree that can be ticked, so the view shows a checkbox only where ticking does something.</summary>
    public bool CanSelect => IsItem && owner?.Selection is not null;

    /// <summary>True when the folder has a selectable checkbox.</summary>
    public bool CanChangeSelection => CanSelect;

    /// <summary>
    /// Two-way bound to the checkbox of a folder row. Saved paths show inherited and partial selection even when descendants are collapsed or not loaded.
    /// Always <see langword="false"/> for loading and error rows, and for a tree without a selection.
    /// </summary>
    public bool? IsSelected
    {
        get
        {
            if (!IsItem || owner?.Selection is not { } selection) return false;
            var selected = selection.IsSelected(Id) || selection.IsSelectedPath(Path);

            return selection.HasPartialSelection(Path) ? null : selected;
        }
        set
        {
            if (!IsItem || owner?.Selection is not { } selection || value is null) return;

            selection.SetFolderSelection(Id, Path, parent?.Path ?? string.Empty, value.Value);
            owner.RefreshSelectionStates();
        }
    }

    internal static FolderNodeViewModel Loading() => new(FolderRowKind.Loading, string.Empty, PresentationConstants.LoadingFoldersText, null);

    internal static FolderNodeViewModel Failure(string message) => new(FolderRowKind.Error, string.Empty, message, null);

    internal static FolderNodeViewModel More(string parentId, FolderTreeViewModel owner, ObservableCollection<FolderNodeViewModel> level, FolderNodeViewModel? parent) => new(FolderRowKind.More, parentId, PresentationConstants.MoreFoldersText, owner, level, parent);

    /// <summary>
    /// Lists the folders inside this one and shows them as children, or shows an error row when listing fails. Does nothing for loading and error rows,
    /// and for a folder whose subfolders are already shown. Cancellation surfaces as <see cref="OperationCanceledException"/>. Also exposed to the view as <c>ExpandCommand</c>.
    /// </summary>
    [RelayCommand]
    public async Task ExpandAsync(CancellationToken cancellationToken)
    {
        if (Kind != FolderRowKind.Folder || loaded || owner is null) return;

        Replace([Loading()]);
        var rows = await owner.ListAsync(Option.Some(Id), 0, Children, this, cancellationToken);
        loaded = rows.All(row => row.Kind != FolderRowKind.Error);
        Replace(rows);
    }

    /// <summary>
    /// Lists the next page of the folders beside this more row and shows them in its place, followed by a new more row while folders remain. When listing fails, an error row shows above this row so it can be chosen again.
    /// Does nothing for any other row. Cancellation surfaces as <see cref="OperationCanceledException"/>. Also exposed to the view as <c>LoadMoreCommand</c>.
    /// </summary>
    [RelayCommand]
    public async Task LoadMoreAsync(CancellationToken cancellationToken)
    {
        if (Kind != FolderRowKind.More || owner is null) return;

        var rows = await owner.ListAsync(Id.Length == 0 ? Option.None<string>() : Option.Some(Id), level.Count(row => row.IsItem), level, parent, cancellationToken);
        foreach (var stale in level.Where(row => row.Kind is FolderRowKind.Error or FolderRowKind.More).ToList()) level.Remove(stale);
        foreach (var row in rows) level.Add(row);
        if (rows.Any(row => row.Kind == FolderRowKind.Error)) level.Add(this);
        owner.RefreshSelectionStates();
    }

    partial void OnIsExpandedChanged(bool value)
    {
        if (value) ExpandCommand.Execute(null);
    }

    private void Replace(IReadOnlyList<FolderNodeViewModel> rows)
    {
        Children.Clear();
        foreach (var row in rows) Children.Add(row);
        owner?.RefreshSelectionStates();
    }

    internal void RefreshSelectionState()
    {
        OnPropertyChanged(nameof(IsSelected));
        OnPropertyChanged(nameof(CanChangeSelection));
        foreach (var child in Children) child.RefreshSelectionState();
    }

}
