using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.PhotoAndFileManager.Wallpaper;

/// <summary>
/// A folder in the wallpaper's folder tree, with the photos in it and below it. Ticked, it is excluded from the wallpaper;
/// a folder below an excluded one shows as ticked and cannot be changed, because the folder above already covers it.
/// </summary>
/// <param name="name">The name shown: the folder's own name, or the full path for the top of the tree.</param>
/// <param name="folder">The full folder path.</param>
/// <param name="parent">The folder above; <see langword="null"/> for the top of the tree.</param>
internal sealed partial class FolderNode(string name, string folder, FolderNode? parent) : ObservableObject
{
    /// <summary>The name shown: the folder's own name, or the full path for the top of the tree.</summary>
    public string Name => name;

    /// <summary>The full folder path.</summary>
    public string Folder => folder;

    /// <summary>The photos in this folder and the folders below it.</summary>
    public int Count { get; internal set; }

    /// <summary>The folders directly below, sorted by name.</summary>
    public List<FolderNode> Children { get; } = [];

    /// <summary>Whether the tree shows the folders below; only the top of the tree starts open.</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; } = parent is null;

    /// <summary>Whether this folder itself is excluded from the wallpaper.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChecked))]
    public partial bool IsExcluded { get; set; }

    /// <summary>Whether a folder above is excluded, which excludes this one too.</summary>
    public bool IsCovered => parent is not null && (parent.IsExcluded || parent.IsCovered);

    /// <summary>The tick shown: excluded itself or covered by a folder above; setting it excludes or includes this folder.</summary>
    public bool IsChecked
    {
        get => IsExcluded || IsCovered;
        set => IsExcluded = value;
    }

    /// <summary>This folder and every folder below it, top down.</summary>
    public IEnumerable<FolderNode> SelfAndBelow() => [this, .. Children.SelectMany(child => child.SelfAndBelow())];

    internal FolderNode Child(string childName)
    {
        if (Children.Find(child => child.Name == childName) is { } existing) return existing;

        var created = new FolderNode(childName, Path.Combine(folder, childName), this);
        Children.Add(created);

        return created;
    }

    partial void OnIsExcludedChanged(bool value)
    {
        foreach (var below in Children.SelectMany(child => child.SelfAndBelow())) below.CoverChanged();
    }

    private void CoverChanged()
    {
        OnPropertyChanged(nameof(IsCovered));
        OnPropertyChanged(nameof(IsChecked));
    }
}

/// <summary>Builds the wallpaper's folder tree from the folders that hold photos.</summary>
internal static class FolderTree
{
    /// <summary>
    /// The tree of <paramref name="photosPerFolder"/>, topped by the deepest folder they all share, so it opens at the synced folders rather than at <c>/</c>.
    /// Each folder counts its own photos and those below it; folders are sorted by name.
    /// </summary>
    /// <param name="photosPerFolder">Full folder paths and the photos directly in each.</param>
    /// <returns>The top of the tree; none when there are no folders.</returns>
    public static FolderNode? Build(IReadOnlyDictionary<string, int> photosPerFolder)
    {
        if (photosPerFolder.Count == 0) return null;

        var parts = photosPerFolder.Keys.Select(Parts).ToList();
        var shared = parts.Aggregate((first, second) => [.. first.Zip(second).TakeWhile(pair => pair.First == pair.Second).Select(pair => pair.First)]);
        var top = Path.DirectorySeparatorChar + string.Join(Path.DirectorySeparatorChar, shared);
        var root = new FolderNode(top, top, null);
        foreach (var (folder, count) in photosPerFolder)
        {
            var node = Parts(folder).Skip(shared.Length).Aggregate(root, (above, part) => above.Child(part));
            node.Count += count;
        }

        Total(root);

        return root;
    }

    private static string[] Parts(string folder) => folder.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);

    // Adds the folders below to each count, and sorts each level by name.
    private static int Total(FolderNode node)
    {
        node.Children.Sort((first, second) => string.Compare(first.Name, second.Name, StringComparison.CurrentCultureIgnoreCase));
        node.Count += node.Children.Sum(Total);

        return node.Count;
    }
}
