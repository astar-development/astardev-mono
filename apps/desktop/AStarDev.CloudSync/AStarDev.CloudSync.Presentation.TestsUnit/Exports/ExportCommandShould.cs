using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Exports;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.TestsUnit.Exports;

public sealed class ExportCommandShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task hand_the_sink_the_daemon_csv_as_utf8_under_the_suggested_name()
    {
        var client = new FakeIpcClient([], available: true) { ExportReply = _ => new Ok<ExportView, IpcError>(new ExportView("née,b\r\n")) };
        var sink = new RecordingSink();

        var result = await new ExportCommand(() => client, sink).RunAsync(new ExportHistory(new GetHistory()), "history.csv", Token);

        result.ShouldBeOfType<Ok<Unit, ConnectFailure>>();
        sink.Name.ShouldBe("history.csv");
        sink.Delivered.ShouldBe("née,b\r\n"u8.ToArray());
    }

    [Fact]
    public async Task ask_the_daemon_nothing_when_the_sink_does_not_fetch()
    {
        var asked = false;
        var client = new FakeIpcClient([], available: true) { ExportReply = _ => { asked = true; return new Ok<ExportView, IpcError>(new ExportView("x")); } };

        var result = await new ExportCommand(() => client, new RecordingSink { Fetches = false }).RunAsync(new ExportHistory(new GetHistory()), "history.csv", Token);

        result.ShouldBeOfType<Ok<Unit, ConnectFailure>>();
        asked.ShouldBeFalse();
    }

    [Fact]
    public async Task return_the_daemon_failure_and_deliver_nothing()
    {
        var client = new FakeIpcClient([], available: true) { ExportReply = _ => new Fail<ExportView, IpcError>(new HandlerFailed("The audit trail could not be read.")) };
        var sink = new RecordingSink();

        var result = await new ExportCommand(() => client, sink).RunAsync(new ExportHistory(new GetHistory()), "history.csv", Token);

        result.ShouldBeOfType<Fail<Unit, ConnectFailure>>().Error.Message.ShouldBe("The audit trail could not be read.");
        sink.Delivered.ShouldBeNull();
    }

    [Fact]
    public async Task return_a_connect_failure_when_the_daemon_is_unreachable()
    {
        var result = await new ExportCommand(() => new FakeIpcClient([], available: false), new RecordingSink()).RunAsync(new ExportHistory(new GetHistory()), "history.csv", Token);

        result.ShouldBeOfType<Fail<Unit, ConnectFailure>>();
    }

    private sealed class RecordingSink : IExportSink
    {
        public bool Fetches { get; init; } = true;

        public string? Name { get; private set; }

        public byte[]? Delivered { get; private set; }

        public async Task<Result<Unit, ConnectFailure>> DeliverAsync(string suggestedName, Func<CancellationToken, Task<Result<byte[], ConnectFailure>>> fetch, CancellationToken cancellationToken)
        {
            Name = suggestedName;
            if (!Fetches) return new Ok<Unit, ConnectFailure>(Unit.Instance);

            return (await fetch(cancellationToken)).Map(file =>
            {
                Delivered = file;

                return Unit.Instance;
            });
        }
    }
}
