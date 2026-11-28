using System.Net;
using System.Text;

namespace AStarDev.CloudSync.TestsIntegration;

internal sealed class QueuedGraphHandler : HttpMessageHandler
{
    private readonly Queue<Func<CancellationToken, Task<HttpResponseMessage>>> responses = new();

    public QueuedGraphHandler Then(HttpStatusCode status, string json = "{}") => Then(status, new StringContent(json, Encoding.UTF8, "application/json"));

    public QueuedGraphHandler Then(HttpStatusCode status, HttpContent content)
    {
        responses.Enqueue(_ => Task.FromResult(new HttpResponseMessage(status) { Content = content }));

        return this;
    }

    public QueuedGraphHandler ThenHang()
    {
        responses.Enqueue(async token =>
        {
            await Task.Delay(Timeout.Infinite, token);

            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return responses.Dequeue()(cancellationToken);
    }
}
