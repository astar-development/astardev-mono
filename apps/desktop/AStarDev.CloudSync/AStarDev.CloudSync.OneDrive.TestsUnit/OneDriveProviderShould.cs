using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AStarDev.CloudSync.OneDrive.TestsUnit;

public sealed class OneDriveProviderShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task fail_to_connect_with_a_clear_message_when_no_client_id_is_configured()
    {
        using var telemetry = new OneDriveTelemetry();
        using var client = new HttpClient(new FakeGraphHandler(_ => FakeGraphHandler.Json("{}")));
        var accounts = TestAccounts.For(client, telemetry);
        var provider = new OneDriveProvider(Options.Create(new OneDriveSettings()), new UnusedStore(), accounts, TimeProvider.System, TestMarker.Create(), NullLogger<OneDriveProvider>.Instance);

        var result = await provider.ConnectAsync(Token);

        var error = result.ShouldBeOfType<Fail<ProviderAccount, ProviderError>>().Error.Value.ShouldBeOfType<AuthenticationFailed>();
        error.Message.ShouldContain("client id");
        accounts.For("id").Holder.Current.ShouldBeNull();
    }

    [Fact]
    public async Task list_the_drive_root_through_graph()
    {
        using var telemetry = new OneDriveTelemetry();
        var handler = new FakeGraphHandler(_ => FakeGraphHandler.Json("""{ "value": [ { "id": "a", "name": "a.txt", "size": 1, "lastModifiedDateTime": "2026-01-01T00:00:00Z", "file": {}, "parentReference": { "path": "/drive/root:" } } ] }"""));
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://graph.test/v1.0/") };
        var provider = new OneDriveProvider(Options.Create(new OneDriveSettings()), new UnusedStore(), TestAccounts.For(client, telemetry), TimeProvider.System, TestMarker.Create(), NullLogger<OneDriveProvider>.Instance);

        var result = await provider.GetSnapshotAsync("id", new RemoteItemId("root"), null, Token);

        result.ShouldBeOfType<Ok<ProviderSnapshotPage, ProviderError>>().Value.Items.Count.ShouldBe(1);
    }

    [Fact]
    public async Task honour_cancellation_when_connecting()
    {
        using var telemetry = new OneDriveTelemetry();
        using var client = new HttpClient(new FakeGraphHandler(_ => FakeGraphHandler.Json("{}")));
        var provider = new OneDriveProvider(Options.Create(new OneDriveSettings { ClientId = "id" }), new UnusedStore(), TestAccounts.For(client, telemetry), TimeProvider.System, TestMarker.Create(), NullLogger<OneDriveProvider>.Instance);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => provider.ConnectAsync(cancelled.Token));
    }

    [Fact]
    public async Task fail_to_reconnect_with_a_clear_message_when_no_client_id_is_configured()
    {
        using var telemetry = new OneDriveTelemetry();
        using var client = new HttpClient(new FakeGraphHandler(_ => FakeGraphHandler.Json("{}")));
        var provider = new OneDriveProvider(Options.Create(new OneDriveSettings()), new UnusedStore(), TestAccounts.For(client, telemetry), TimeProvider.System, TestMarker.Create(), NullLogger<OneDriveProvider>.Instance);

        var result = await provider.ReconnectAsync("id", Token);

        result.ShouldBeOfType<Fail<ProviderAccount, ProviderError>>().Error.Value.ShouldBeOfType<AuthenticationFailed>().Message.ShouldContain("client id");
    }

    [Fact]
    public async Task keep_the_token_and_say_why_when_disconnecting_without_a_client_id()
    {
        using var telemetry = new OneDriveTelemetry();
        using var client = new HttpClient(new FakeGraphHandler(_ => FakeGraphHandler.Json("{}")));
        var accounts = TestAccounts.For(client, telemetry);
        accounts.Set("id", "token");
        var provider = new OneDriveProvider(Options.Create(new OneDriveSettings()), new UnusedStore(), accounts, TimeProvider.System, TestMarker.Create(), NullLogger<OneDriveProvider>.Instance);

        var result = await provider.DisconnectAsync("id", Token);

        result.ShouldBeOfType<Fail<Unit, ProviderError>>().Error.Value.ShouldBeOfType<AuthenticationFailed>().Message.ShouldContain("client id");
        accounts.For("id").Holder.Current.ShouldBe("token");
    }

    [Fact]
    public async Task honour_cancellation_when_disconnecting()
    {
        using var telemetry = new OneDriveTelemetry();
        using var client = new HttpClient(new FakeGraphHandler(_ => FakeGraphHandler.Json("{}")));
        var provider = new OneDriveProvider(Options.Create(new OneDriveSettings { ClientId = "id" }), new UnusedStore(), TestAccounts.For(client, telemetry), TimeProvider.System, TestMarker.Create(), NullLogger<OneDriveProvider>.Instance);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => provider.DisconnectAsync("id", cancelled.Token));
    }

    private sealed class UnusedStore : ITokenCacheStore
    {
        public Task<Result<LoadedTokenCache, ProviderError>> LoadAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            return Task.FromResult<Result<LoadedTokenCache, ProviderError>>(new Ok<LoadedTokenCache, ProviderError>(new StoredTokenCache([])));
        }

        public Task<Result<Unit, ProviderError>> ClearAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            return Task.FromResult<Result<Unit, ProviderError>>(new Ok<Unit, ProviderError>(Unit.Instance));
        }

        public Task<Result<Unit, ProviderError>> SaveAsync(byte[] cache, CancellationToken cancellationToken)
            => Task.FromResult<Result<Unit, ProviderError>>(new Ok<Unit, ProviderError>(Unit.Instance));
    }
}
