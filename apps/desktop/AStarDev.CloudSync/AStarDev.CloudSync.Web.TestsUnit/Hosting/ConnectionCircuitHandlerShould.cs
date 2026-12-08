using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Hosting;

namespace AStarDev.CloudSync.Web.TestsUnit.Hosting;

public sealed class ConnectionCircuitHandlerShould
{
    [Fact]
    public async Task connect_when_the_circuit_opens_and_stop_when_it_closes()
    {
        var created = 0;
        IIpcClient Create()
        {
            Interlocked.Increment(ref created);

            return new FakeIpcClient([], available: false);
        }

        var connection = new ConnectionViewModel(Create, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), action => action());
        await using var handler = new ConnectionCircuitHandler(connection);

        await handler.OnCircuitOpenedAsync(null!, Xunit.TestContext.Current.CancellationToken);
        await handler.OnCircuitClosedAsync(null!, Xunit.TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);

        created.ShouldBe(1);
        connection.State.ShouldBe(ConnectionState.Disconnected);
    }
}
