using AStarDev.PhotoAndFileManager.Wallpaper;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Wallpaper;

public sealed class FolderTreeShould
{
    [Fact]
    public void start_at_the_folder_all_photos_share_and_count_the_photos_below_each_folder()
    {
        var root = FolderTree.Build(new Dictionary<string, int>
        {
            ["/home/ada/OneDrive/Pictures/Holidays/2019"] = 3,
            ["/home/ada/OneDrive/Pictures/Holidays"] = 1,
            ["/home/ada/OneDrive/Pictures/Family"] = 2,
            ["/home/ada/OneDrive/Camera Roll"] = 4
        })!;

        (root.Name, root.Folder, root.Count, root.IsExpanded).ShouldBe(("/home/ada/OneDrive", "/home/ada/OneDrive", 10, true));
        root.Children.Select(child => (child.Name, child.Count)).ShouldBe([("Camera Roll", 4), ("Pictures", 6)]);
        var pictures = root.Children[1];
        pictures.Children.Select(child => (child.Name, child.Folder, child.Count)).ShouldBe(
            [("Family", "/home/ada/OneDrive/Pictures/Family", 2), ("Holidays", "/home/ada/OneDrive/Pictures/Holidays", 4)]);
        pictures.IsExpanded.ShouldBeFalse();
    }

    [Fact]
    public void have_no_tree_without_folders() => FolderTree.Build(new Dictionary<string, int>()).ShouldBeNull();

    [Fact]
    public void show_the_folders_below_an_excluded_folder_as_ticked_and_covered()
    {
        var root = FolderTree.Build(new Dictionary<string, int> { ["/photos/Private/2019/May"] = 1, ["/photos/Public"] = 1 })!;
        var (privateFolder, may) = (root.Children[0], root.Children[0].Children[0].Children[0]);
        var changed = new List<string?>();
        may.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        privateFolder.IsChecked = true;

        (privateFolder.IsExcluded, privateFolder.IsCovered).ShouldBe((true, false));
        (may.IsExcluded, may.IsCovered, may.IsChecked).ShouldBe((false, true, true));
        root.Children[1].IsChecked.ShouldBeFalse();
        changed.ShouldContain(nameof(FolderNode.IsChecked));
    }
}
