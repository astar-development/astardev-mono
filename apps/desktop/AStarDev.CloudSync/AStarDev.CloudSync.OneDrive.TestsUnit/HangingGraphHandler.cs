namespace AStarDev.CloudSync.OneDrive.TestsUnit;

internal sealed class HangingGraphHandler(Func<HttpRequestMessage, bool> hangs, Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (hangs(request)) await Task.Delay(Timeout.Infinite, cancellationToken);

        return respond(request);
    }
}
