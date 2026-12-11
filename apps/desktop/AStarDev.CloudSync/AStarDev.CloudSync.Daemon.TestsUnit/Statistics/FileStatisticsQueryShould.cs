using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Statistics;

public sealed class FileStatisticsQueryShould
{
    private static readonly TimeZoneInfo PlusTwo = TimeZoneInfo.CreateCustomTimeZone("Test+2", TimeSpan.FromHours(2), "Test+2", "Test+2");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task start_today_this_week_on_monday_and_this_month_at_local_midnight()
    {
        var store = new StubStore(Empty());
        var thursdayLocal = new DateTimeOffset(2026, 12, 10, 23, 30, 0, TimeSpan.FromHours(2));

        await Query(store, thursdayLocal).HandleAsync(new GetFileStatistics(), Token);

        var asked = store.Asked.ShouldNotBeNull();
        asked.TodayStart.ShouldBe(new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.FromHours(2)));
        asked.WeekStart.ShouldBe(new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.FromHours(2)));
        asked.MonthStart.ShouldBe(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(2)));
    }

    [Fact]
    public async Task ask_for_the_last_thirty_days_oldest_first_each_starting_at_local_midnight()
    {
        var store = new StubStore(Empty());
        var thursdayLocal = new DateTimeOffset(2026, 12, 10, 23, 30, 0, TimeSpan.FromHours(2));

        await Query(store, thursdayLocal).HandleAsync(new GetFileStatistics(), Token);

        var days = store.Asked.ShouldNotBeNull().DayStarts;
        days.Count.ShouldBe(30);
        days[0].ShouldBe(new DateTimeOffset(2026, 11, 11, 0, 0, 0, TimeSpan.FromHours(2)));
        days[^1].ShouldBe(new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.FromHours(2)));
        days.ShouldBe([.. days.Order()]);
    }

    [Fact]
    public async Task give_each_daily_count_its_local_day()
    {
        var store = new StubStore(Empty(), echoDays: true);

        var view = Ok(await Query(store).HandleAsync(new GetFileStatistics(), Token));

        view.NewFilesByDay.Count.ShouldBe(30);
        view.NewFilesByDay[0].ShouldBe(new DailyNewFilesView(new DateOnly(2026, 11, 12), 1));
        view.NewFilesByDay[^1].ShouldBe(new DailyNewFilesView(new DateOnly(2026, 12, 11), 30));
    }

    [Fact]
    public async Task start_the_week_today_on_a_monday_and_six_days_back_on_a_sunday()
    {
        var monday = new StubStore(Empty());
        var sunday = new StubStore(Empty());

        await Query(monday, new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.FromHours(2))).HandleAsync(new GetFileStatistics(), Token);
        await Query(sunday, new DateTimeOffset(2026, 12, 13, 9, 0, 0, TimeSpan.FromHours(2))).HandleAsync(new GetFileStatistics(), Token);

        monday.Asked.ShouldNotBeNull().WeekStart.Day.ShouldBe(7);
        sunday.Asked.ShouldNotBeNull().WeekStart.Day.ShouldBe(7);
    }

    [Fact]
    public async Task ask_for_image_extensions_only_when_images_only_is_set()
    {
        var all = new StubStore(Empty());
        var images = new StubStore(Empty());

        await Query(all).HandleAsync(new GetFileStatistics(), Token);
        await Query(images).HandleAsync(new GetFileStatistics(ImagesOnly: true), Token);

        all.Asked.ShouldNotBeNull().Extensions.ShouldBeEmpty();
        images.Asked.ShouldNotBeNull().Extensions.ShouldContain("jpg");
        images.Asked.ShouldNotBeNull().Extensions.ShouldContain("heic");
        images.Asked.ShouldNotBeNull().Extensions.ShouldAllBe(extension => extension == extension.ToLowerInvariant() && !extension.StartsWith('.'));
    }

    [Fact]
    public async Task pass_the_account_and_bring_the_largest_count_into_range()
    {
        var account = Guid.NewGuid();
        var store = new StubStore(Empty());
        var negative = new StubStore(Empty());

        await Query(store).HandleAsync(new GetFileStatistics(account, false, 500), Token);
        await Query(negative).HandleAsync(new GetFileStatistics(LargestCount: -1), Token);

        store.Asked.ShouldNotBeNull().Account.ShouldBe(Option.Some(new AccountId(account)));
        store.Asked.ShouldNotBeNull().LargestCount.ShouldBe(100);
        negative.Asked.ShouldNotBeNull().Account.ShouldBe(Option.None<AccountId>());
        negative.Asked.ShouldNotBeNull().LargestCount.ShouldBe(0);
    }

    [Fact]
    public async Task ask_for_size_bands_largest_first_and_give_each_band_its_upper_bound()
    {
        var store = new StubStore(Empty(), echoBands: true);

        var view = Ok(await Query(store).HandleAsync(new GetFileStatistics(), Token));

        var floors = store.Asked.ShouldNotBeNull().SizeBandFloors;
        floors.ShouldBe([.. floors.OrderDescending()]);
        floors[^1].ShouldBe(0);
        view.SizeBands.Select(band => band.MinimumBytes).ShouldBe(floors);
        view.SizeBands[0].MaximumBytes.ShouldBeNull();
        view.SizeBands.Skip(1).Select(band => band.MaximumBytes).ShouldBe([.. floors.SkipLast(1).Select(floor => (long?)floor)]);
    }

    [Fact]
    public async Task map_every_statistic_to_the_view()
    {
        var item = new ItemId(Guid.NewGuid());
        var statistics = Empty() with
        {
            FileCount = 3, TotalBytes = 300, NewToday = 1, NewThisWeek = 2, NewThisMonth = 3, Uncategorised = 1,
            LargestFiles = [new LargeFile(item, new RelativePath("Pictures/big.jpg"), 200, "ada@example.com")],
            Extensions = [new ExtensionCount("jpg", 3, 300)],
            Categories = [new CategoryCount("Photo", 2)]
        };

        var view = Ok(await Query(new StubStore(statistics)).HandleAsync(new GetFileStatistics(), Token));

        (view.FileCount, view.TotalBytes, view.NewFiles, view.UncategorisedCount).ShouldBe((3L, 300L, new NewFilesView(1, 2, 3), 1L));
        view.LargestFiles.ShouldBe([new LargestFileView(item.Value, "Pictures/big.jpg", 200, "ada@example.com")]);
        view.Types.ShouldBe([new FileTypeView("jpg", 3, 300)]);
        view.Categories.ShouldBe([new CategoryCountView("Photo", 2)]);
    }

    [Fact]
    public async Task send_at_most_fifty_file_types_so_the_answer_fits_one_message()
    {
        var statistics = Empty() with { Extensions = [.. Enumerable.Range(0, 60).Select(index => new ExtensionCount($"e{index}", 60 - index, 1))] };

        var view = Ok(await Query(new StubStore(statistics)).HandleAsync(new GetFileStatistics(), Token));

        view.Types.Count.ShouldBe(50);
        view.Types[0].Extension.ShouldBe("e0");
    }

    [Fact]
    public async Task word_a_store_failure_for_the_user()
    {
        var store = new StubStore(new Fail<FileStatistics, StoreError>(new StorageFailed("boom")));

        var result = await Query(store).HandleAsync(new GetFileStatistics(), Token);

        result.ShouldBeOfType<Fail<FileStatisticsView, IpcError>>().Error.Value.ShouldBeOfType<HandlerFailed>().Message.ShouldContain("statistics");
    }

    private static FileStatisticsQuery Query(StubStore store, DateTimeOffset? now = null)
        => new(store, new StubTime(now ?? new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.FromHours(2)), PlusTwo));

    private static FileStatistics Empty() => new(0, 0, 0, 0, 0, [], [], [], [], 0);

    private static FileStatisticsView Ok(Result<FileStatisticsView, IpcError> result) => result.ShouldBeOfType<Ok<FileStatisticsView, IpcError>>().Value;

    private sealed class StubStore(Result<FileStatistics, StoreError> reply, bool echoBands = false, bool echoDays = false) : IFileStatisticsStore
    {
        public StubStore(FileStatistics statistics, bool echoBands = false, bool echoDays = false) : this(new Ok<FileStatistics, StoreError>(statistics), echoBands, echoDays) { }

        public FileStatisticsCriteria? Asked { get; private set; }

        public Task<Result<FileStatistics, StoreError>> ReadAsync(FileStatisticsCriteria criteria, CancellationToken cancellationToken)
        {
            Asked = criteria;

            if (echoBands) return Task.FromResult<Result<FileStatistics, StoreError>>(new Ok<FileStatistics, StoreError>(Empty() with { SizeBands = [.. criteria.SizeBandFloors.Select(floor => new SizeBandCount(floor, 0, 0))] }));
            if (echoDays) return Task.FromResult<Result<FileStatistics, StoreError>>(new Ok<FileStatistics, StoreError>(Empty() with { NewPerDay = [.. criteria.DayStarts.Select((_, index) => index + 1L)] }));

            return Task.FromResult(reply);
        }
    }

    private sealed class StubTime(DateTimeOffset now, TimeZoneInfo zone) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => zone;

        public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
    }
}
