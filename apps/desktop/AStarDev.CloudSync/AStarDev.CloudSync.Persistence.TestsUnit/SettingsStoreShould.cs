using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class SettingsStoreShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task return_the_default_for_a_setting_never_saved()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);

        var result = await host.Services.GetRequiredService<ISettingsStore>().GetAllAsync(Token);

        result.ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, StoreError>>().Value.ShouldBe(new Dictionary<string, string>
        {
            [SettingNames.Theme] = "Dark",
            [SettingNames.Language] = "en-GB",
            [SettingNames.NotifyOnConflict] = "true",
            [SettingNames.NotifyOnError] = "true",
            [SettingNames.NotifyOnCompletion] = "false",
            [SettingNames.FolderScannedMutedAccounts] = "",
            [SettingNames.AuditRetentionDays] = "90",
            [SettingNames.TelemetryRetentionDays] = "7",
            [SettingNames.OperationRetentionDays] = "30",
            [SettingNames.ExtraParallelOperations] = "4",
            [SettingNames.SearchThumbnails] = "true",
            [SettingNames.SearchThumbnailSize] = "64",
            [SettingNames.DuplicatesThumbnailSize] = "64"
        }, ignoreOrder: true);
    }

    [Fact]
    public async Task persist_a_saved_value_across_a_new_context()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var store = host.Services.GetRequiredService<ISettingsStore>();

        await store.SetAsync(SettingNames.AuditRetentionDays, "30", Token);
        await store.SetAsync(SettingNames.AuditRetentionDays, "45", Token);
        var result = await store.GetAllAsync(Token);

        var settings = result.ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, StoreError>>().Value;
        settings[SettingNames.AuditRetentionDays].ShouldBe("45");
        settings[SettingNames.TelemetryRetentionDays].ShouldBe("7");
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Hacker")]
    [InlineData("Purple Unicorn")]
    public async Task accept_every_theme_the_ui_offers(string theme)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);

        var result = await host.Services.GetRequiredService<ISettingsStore>().SetAsync(SettingNames.Theme, theme, Token);

        result.ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    [Theory]
    [InlineData("en-GB")]
    [InlineData("es-ES")]
    [InlineData("fil-PH")]
    public async Task accept_a_language_tag(string language)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);

        var result = await host.Services.GetRequiredService<ISettingsStore>().SetAsync(SettingNames.Language, language, Token);

        result.ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("4")]
    [InlineData("6")]
    [InlineData("8")]
    public async Task accept_every_allowed_extra_parallel_operations_value(string extra)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);

        var result = await host.Services.GetRequiredService<ISettingsStore>().SetAsync(SettingNames.ExtraParallelOperations, extra, Token);

        result.ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("0f8fad5b-d9cb-469f-a165-70867728950e")]
    [InlineData("0f8fad5b-d9cb-469f-a165-70867728950e,7c9e6679-7425-40de-944b-e07fc1f90ae7")]
    public async Task accept_an_empty_or_comma_separated_list_of_muted_account_ids(string accounts)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);

        var result = await host.Services.GetRequiredService<ISettingsStore>().SetAsync(SettingNames.FolderScannedMutedAccounts, accounts, Token);

        result.ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    [Theory]
    [InlineData(SettingNames.SearchThumbnailSize, "48")]
    [InlineData(SettingNames.SearchThumbnailSize, "160")]
    [InlineData(SettingNames.DuplicatesThumbnailSize, "256")]
    public async Task accept_a_thumbnail_size_the_slider_offers(string name, string size)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);

        var result = await host.Services.GetRequiredService<ISettingsStore>().SetAsync(name, size, Token);

        result.ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    [Fact]
    public async Task return_a_failure_for_an_unknown_setting()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);

        var result = await host.Services.GetRequiredService<ISettingsStore>().SetAsync("colour", "red", Token);

        result.ShouldBeOfType<Fail<Unit, StoreError>>().Error.Value.ShouldBe(new UnknownSetting("colour"));
    }

    [Theory]
    [InlineData(SettingNames.Theme, "Purple")]
    [InlineData(SettingNames.Language, "")]
    [InlineData(SettingNames.Language, "english")]
    [InlineData(SettingNames.Language, "en-gb")]
    [InlineData(SettingNames.NotifyOnError, "yes")]
    [InlineData(SettingNames.AuditRetentionDays, "0")]
    [InlineData(SettingNames.AuditRetentionDays, "-3")]
    [InlineData(SettingNames.TelemetryRetentionDays, "seven")]
    [InlineData(SettingNames.TelemetryRetentionDays, "")]
    [InlineData(SettingNames.ExtraParallelOperations, "3")]
    [InlineData(SettingNames.ExtraParallelOperations, "-1")]
    [InlineData(SettingNames.ExtraParallelOperations, "16")]
    [InlineData(SettingNames.SearchThumbnailSize, "32")]
    [InlineData(SettingNames.SearchThumbnailSize, "70")]
    [InlineData(SettingNames.DuplicatesThumbnailSize, "272")]
    [InlineData(SettingNames.DuplicatesThumbnailSize, "big")]
    [InlineData(SettingNames.FolderScannedMutedAccounts, "not-an-id")]
    [InlineData(SettingNames.FolderScannedMutedAccounts, "0f8fad5b-d9cb-469f-a165-70867728950e,")]
    public async Task return_a_failure_for_a_value_the_setting_does_not_allow(string name, string value)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var store = host.Services.GetRequiredService<ISettingsStore>();

        var result = await store.SetAsync(name, value, Token);
        var settings = await store.GetAllAsync(Token);

        result.ShouldBeOfType<Fail<Unit, StoreError>>().Error.Value.ShouldBe(new InvalidSettingValue(name, value));
        settings.ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, StoreError>>().Value[name].ShouldNotBe(value);
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var store = host.Services.GetRequiredService<ISettingsStore>();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => store.GetAllAsync(cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => store.SetAsync(SettingNames.Theme, "Light", cancelled.Token));
    }
}
