using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Exports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;

internal sealed class FakeExportSink : IExportSink
{
    public byte[]? Delivered { get; private set; }

    public async Task<Result<Unit, ConnectFailure>> DeliverAsync(string suggestedName, Func<CancellationToken, Task<Result<byte[], ConnectFailure>>> fetch, CancellationToken cancellationToken)
        => await fetch(cancellationToken) switch
        {
            Ok<byte[], ConnectFailure> fetched => Deliver(fetched.Value),
            Fail<byte[], ConnectFailure> failed => new Fail<Unit, ConnectFailure>(failed.Error),
            _ => throw new InvalidOperationException("The fake export fetch returned an unsupported result.")
        };

    private Result<Unit, ConnectFailure> Deliver(byte[] file)
    {
        Delivered = file;

        return new Ok<Unit, ConnectFailure>(Unit.Instance);
    }
}
