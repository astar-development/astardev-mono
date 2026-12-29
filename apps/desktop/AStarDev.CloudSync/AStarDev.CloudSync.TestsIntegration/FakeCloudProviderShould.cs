using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.FakeProvider;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.TestsIntegration;

public sealed class FakeCloudProviderShould
{
    private static readonly RemoteItemId Scope = new("root");

    [Fact]
    public async Task page_through_a_generated_tree_of_the_requested_size()
    {
        var provider = new FakeCloudProvider(pageSize: 40);
        provider.GenerateTree(100);
        var seen = new List<ProviderItem>();
        var pageSizes = new List<int>();
        string? resumeToken = null;

        do
        {
            var page = await provider.GetSnapshotAsync("account", Scope, resumeToken, TestContext.Current.CancellationToken);
            var served = page.ShouldBeOfType<Ok<ProviderSnapshotPage, ProviderError>>().Value;
            pageSizes.Add(served.Items.Count);
            seen.AddRange(served.Items);
            resumeToken = served.ResumeToken;
        }
        while (resumeToken is not null);

        pageSizes.ShouldBe([40, 40, 20]);
        seen.Select(item => item.RemoteItemId).Distinct().Count().ShouldBe(100);
    }

    [Fact]
    public async Task find_a_single_file_by_id_and_by_path_but_never_a_folder()
    {
        var provider = new FakeCloudProvider(pageSize: 10);
        var file = new ProviderItem(new RemoteItemId("a"), new RelativePath("Docs/a.txt"), ItemType.File, 3, DateTimeOffset.UnixEpoch);
        provider.AddChild(Scope, new ProviderItem(new RemoteItemId("d"), new RelativePath("Docs"), ItemType.Folder, 0, DateTimeOffset.UnixEpoch));
        provider.AddChild(new RemoteItemId("d"), file);

        (await IdOfAsync(provider.GetFileAsync("account", file.RemoteItemId, TestContext.Current.CancellationToken))).ShouldBe(Option.Some("a"));
        (await IdOfAsync(provider.FindFileAsync("account", file.Path, TestContext.Current.CancellationToken))).ShouldBe(Option.Some("a"));
        (await IdOfAsync(provider.GetFileAsync("account", new RemoteItemId("d"), TestContext.Current.CancellationToken))).ShouldBe(Option.None<string>());
        (await IdOfAsync(provider.FindFileAsync("account", new RelativePath("Docs"), TestContext.Current.CancellationToken))).ShouldBe(Option.None<string>());
    }

    [Fact]
    public async Task carry_the_quick_xor_hash_of_the_content_it_serves()
    {
        var provider = new FakeCloudProvider(pageSize: 10);
        provider.AddItem(new ProviderItem(new RemoteItemId("a"), new RelativePath("a.txt"), ItemType.File, 3, DateTimeOffset.UnixEpoch));
        provider.AddItem(new ProviderItem(new RemoteItemId("b"), new RelativePath("b.txt"), ItemType.File, 3, DateTimeOffset.UnixEpoch));
        provider.AddItem(new ProviderItem(new RemoteItemId("d"), new RelativePath("Docs"), ItemType.Folder, 0, DateTimeOffset.UnixEpoch));
        provider.Contents[new RemoteItemId("a")] = "abc"u8.ToArray();

        var page = await provider.GetSnapshotAsync("account", Scope, null, TestContext.Current.CancellationToken);

        page.ShouldBeOfType<Ok<ProviderSnapshotPage, ProviderError>>().Value.Items.Select(item => item.ContentHash)
            .ShouldBe([Option.Some("YRDDGAAAAAAAAAAAAwAAAAAAAAA="), Option.None<string>(), Option.None<string>()]);
    }

    [Fact]
    public async Task carry_the_quick_xor_hash_of_generated_files_only()
    {
        var provider = new FakeCloudProvider(pageSize: 10);
        provider.GenerateTree(2);

        var page = await provider.GetSnapshotAsync("account", Scope, null, TestContext.Current.CancellationToken);

        page.ShouldBeOfType<Ok<ProviderSnapshotPage, ProviderError>>().Value.Items.Select(item => item.ContentHash)
            .ShouldBe([Option.None<string>(), Option.Some(QuickXorHash.Compute("item-1"u8).Value)]);
    }

    [Fact]
    public async Task carry_the_quick_xor_hash_of_an_uploaded_file()
    {
        var provider = new FakeCloudProvider(pageSize: 10);
        using var content = new MemoryStream("abc"u8.ToArray());

        var uploaded = await provider.UploadAsync("account", new UploadRequest(new RelativePath("a.txt"), content, DateTimeOffset.UnixEpoch), TestContext.Current.CancellationToken);

        uploaded.ShouldBeOfType<Ok<ProviderItem, ProviderError>>().Value.ContentHash.ShouldBe(Option.Some("YRDDGAAAAAAAAAAAAwAAAAAAAAA="));
    }

    [Fact]
    public async Task list_only_the_children_of_the_requested_parent()
    {
        var provider = new FakeCloudProvider(pageSize: 10);
        var parent = new RemoteItemId("docs");
        var child = new ProviderItem(new RemoteItemId("reports"), new RelativePath("docs/Reports"), ItemType.Folder, 0, DateTimeOffset.UnixEpoch);
        provider.AddChild(parent, child);
        provider.AddChild(new RemoteItemId("other"), child with { RemoteItemId = new RemoteItemId("elsewhere") });

        var listed = await provider.ListChildrenAsync("account", parent, TestContext.Current.CancellationToken);
        var empty = await provider.ListChildrenAsync("account", new RemoteItemId("unknown"), TestContext.Current.CancellationToken);

        listed.ShouldBeOfType<Ok<IReadOnlyList<ProviderItem>, ProviderError>>().Value.ShouldBe([child]);
        empty.ShouldBeOfType<Ok<IReadOnlyList<ProviderItem>, ProviderError>>().Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task tell_the_path_of_a_folder_below_the_root()
    {
        var provider = new FakeCloudProvider(pageSize: 10);
        var reports = new ProviderItem(new RemoteItemId("reports"), new RelativePath("docs/Reports"), ItemType.Folder, 0, DateTimeOffset.UnixEpoch);
        provider.AddChild(Scope, new ProviderItem(new RemoteItemId("docs"), new RelativePath("docs"), ItemType.Folder, 0, DateTimeOffset.UnixEpoch));
        provider.AddChild(new RemoteItemId("docs"), reports);

        var found = await provider.GetFolderPathAsync("account", reports.RemoteItemId, TestContext.Current.CancellationToken);
        var unknown = await provider.GetFolderPathAsync("account", new RemoteItemId("elsewhere"), TestContext.Current.CancellationToken);

        found.ShouldBeOfType<Ok<Option<RelativePath>, ProviderError>>().Value.ShouldBe(Option.Some(reports.Path));
        unknown.ShouldBeOfType<Ok<Option<RelativePath>, ProviderError>>().Value.ShouldBe(Option.None<RelativePath>());
    }

    [Fact]
    public async Task fail_as_scripted_then_succeed()
    {
        var provider = new FakeCloudProvider(pageSize: 10);
        provider.GenerateTree(3);
        provider.ScriptFailures(new Transient("network drop"), new RateLimited(TimeSpan.FromSeconds(7)), new AuthenticationFailed("expired"));

        var first = await provider.GetSnapshotAsync("account", Scope, null, TestContext.Current.CancellationToken);
        var second = await provider.GetSnapshotAsync("account", Scope, null, TestContext.Current.CancellationToken);
        var third = await provider.GetSnapshotAsync("account", Scope, null, TestContext.Current.CancellationToken);
        var fourth = await provider.GetSnapshotAsync("account", Scope, null, TestContext.Current.CancellationToken);

        first.ShouldBeOfType<Fail<ProviderSnapshotPage, ProviderError>>().Error.Value.ShouldBeOfType<Transient>();
        second.ShouldBeOfType<Fail<ProviderSnapshotPage, ProviderError>>().Error.Value.ShouldBeOfType<RateLimited>().RetryAfter.ShouldBe(TimeSpan.FromSeconds(7));
        third.ShouldBeOfType<Fail<ProviderSnapshotPage, ProviderError>>().Error.Value.ShouldBeOfType<AuthenticationFailed>();
        fourth.ShouldBeOfType<Ok<ProviderSnapshotPage, ProviderError>>().Value.Items.Count.ShouldBe(3);
    }

    [Fact]
    public async Task connect_to_a_fake_account()
    {
        var provider = new FakeCloudProvider(pageSize: 10);

        var result = await provider.ConnectAsync(TestContext.Current.CancellationToken);

        result.ShouldBeOfType<Ok<ProviderAccount, ProviderError>>().Value.AccountIdentifier.ShouldBe("fake-account");
    }

    [Fact]
    public async Task fail_connect_as_scripted()
    {
        var provider = new FakeCloudProvider(pageSize: 10);
        provider.ScriptFailures(new AuthenticationFailed("refused"));

        var result = await provider.ConnectAsync(TestContext.Current.CancellationToken);

        result.ShouldBeOfType<Fail<ProviderAccount, ProviderError>>().Error.Value.ShouldBeOfType<AuthenticationFailed>();
    }

    [Fact]
    public async Task throw_when_the_snapshot_is_cancelled()
    {
        var provider = new FakeCloudProvider(pageSize: 10);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => provider.GetSnapshotAsync("account", Scope, null, cancellation.Token));
    }

    [Fact]
    public async Task throw_when_the_connect_is_cancelled()
    {
        var provider = new FakeCloudProvider(pageSize: 10);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => provider.ConnectAsync(cancellation.Token));
    }

    [Fact]
    public async Task report_the_configured_drive_info()
    {
        var provider = new FakeCloudProvider(pageSize: 10) { DriveInfo = new ProviderDriveInfo(30, 70, 100, Option.Some(1234L)) };

        var result = await provider.GetDriveInfoAsync("account", TestContext.Current.CancellationToken);

        var info = result.ShouldBeOfType<Ok<ProviderDriveInfo, ProviderError>>().Value;
        (info.UsedBytes, info.RemainingBytes, info.TotalBytes).ShouldBe((30L, 70L, 100L));
        info.ItemCountEstimate.ShouldBe(Option.Some(1234L));
    }

    [Fact]
    public async Task fail_the_drive_info_with_a_scripted_failure()
    {
        var provider = new FakeCloudProvider(pageSize: 10);
        provider.ScriptFailures(new Transient("down"));

        var result = await provider.GetDriveInfoAsync("account", TestContext.Current.CancellationToken);

        result.ShouldBeOfType<Fail<ProviderDriveInfo, ProviderError>>().Error.Value.ShouldBeOfType<Transient>();
    }

    [Fact]
    public async Task throw_when_the_drive_info_is_cancelled()
    {
        var provider = new FakeCloudProvider(pageSize: 10);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => provider.GetDriveInfoAsync("account", cancellation.Token));
    }

    private static async Task<Option<string>> IdOfAsync(Task<Result<Option<ProviderItem>, ProviderError>> lookup)
        => (await lookup).ShouldBeOfType<Ok<Option<ProviderItem>, ProviderError>>().Value.Map(item => item.RemoteItemId.Value);
}
