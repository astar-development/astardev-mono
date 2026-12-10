using AStarDev.CloudSync.Web.Platform;

namespace AStarDev.CloudSync.Web.TestsUnit.Platform;

public sealed class ServerFolderPickerShould : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("cloudsync-picker-").FullName;

    private static CancellationToken Token => Xunit.TestContext.Current.CancellationToken;

    [Fact]
    public void list_the_folders_of_the_start_folder_in_name_order_without_files_hidden_folders_or_links()
    {
        Directory.CreateDirectory(Path.Combine(root, "beta"));
        Directory.CreateDirectory(Path.Combine(root, "Alpha"));
        Directory.CreateDirectory(Path.Combine(root, ".hidden"));
        File.WriteAllText(Path.Combine(root, "file.txt"), "x");
        Directory.CreateSymbolicLink(Path.Combine(root, "link"), Path.GetTempPath());
        var picker = new ServerFolderPicker(root);

        _ = picker.PickFolderAsync(Token);

        picker.IsOpen.ShouldBeTrue();
        picker.CurrentFolder.ShouldBe(root);
        picker.Folders.ShouldBe(["Alpha", "beta"]);
    }

    [Fact]
    public async Task return_the_folder_the_user_browsed_into_and_chose()
    {
        Directory.CreateDirectory(Path.Combine(root, "Docs", "Work"));
        var picker = new ServerFolderPicker(root);
        var pick = picker.PickFolderAsync(Token);

        picker.Open("Docs");
        picker.Open("Work");
        picker.Up();
        picker.Choose();

        (await pick).ShouldBe(Path.Combine(root, "Docs"));
        picker.IsOpen.ShouldBeFalse();
    }

    [Theory]
    [InlineData("..")]
    [InlineData("/etc")]
    [InlineData("missing")]
    public void stay_put_when_asked_to_open_a_name_it_did_not_list(string name)
    {
        var picker = new ServerFolderPicker(root);
        _ = picker.PickFolderAsync(Token);

        picker.Open(name);

        picker.CurrentFolder.ShouldBe(root);
    }

    [Fact]
    public async Task return_no_folder_when_the_user_cancels()
    {
        var picker = new ServerFolderPicker(root);
        var pick = picker.PickFolderAsync(Token);

        picker.Cancel();

        (await pick).ShouldBeNull();
        picker.IsOpen.ShouldBeFalse();
    }

    [Fact]
    public async Task close_and_surface_a_cancellation_the_caller_asked_for()
    {
        var picker = new ServerFolderPicker(root);
        using var cancel = new CancellationTokenSource();
        var pick = picker.PickFolderAsync(cancel.Token);

        await cancel.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => pick);
        picker.IsOpen.ShouldBeFalse();
    }

    [Fact]
    public void say_a_folder_cannot_be_read_instead_of_failing()
    {
        var picker = new ServerFolderPicker(Path.Combine(root, "missing"));

        _ = picker.PickFolderAsync(Token);

        picker.IsUnreadable.ShouldBeTrue();
        picker.Folders.ShouldBeEmpty();
    }

    [Fact]
    public void tell_the_page_when_it_opens_moves_and_closes()
    {
        Directory.CreateDirectory(Path.Combine(root, "Docs"));
        var picker = new ServerFolderPicker(root);
        var changes = 0;
        picker.Changed += (_, _) => changes++;

        _ = picker.PickFolderAsync(Token);
        picker.Open("Docs");
        picker.Choose();

        changes.ShouldBe(3);
    }

    public void Dispose() => Directory.Delete(root, recursive: true);
}
