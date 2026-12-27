using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using AStarDev.PhotoAndFileManager.Ai;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Ai;

/// <summary>Serves model files from memory, honouring byte ranges, and records every request; or fails as if offline.</summary>
internal sealed class FakeModelServer : HttpMessageHandler
{
    private readonly Dictionary<Uri, byte[]> files = [];

    public List<HttpRequestMessage> Requests { get; } = [];

    public bool Offline { get; set; }

    /// <summary>Serves <paramref name="content"/> as a model whose checksum is <paramref name="sha256"/>, the true one by default.</summary>
    public AiModel Serve(string name, byte[] content, string? sha256 = null)
    {
        var model = new AiModel(name, "v1", $"{name}.onnx", new Uri($"https://models.test/{name}.onnx"), sha256 ?? Convert.ToHexStringLower(SHA256.HashData(content)), content.Length, "MIT");
        files[model.Source] = content;

        return model;
    }

    public HttpClient Client() => new(this);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (Offline) throw new HttpRequestException("Name or service not known");
        if (!files.TryGetValue(request.RequestUri!, out var content)) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

        var from = request.Headers.Range?.Ranges.Single().From ?? 0;
        var response = new HttpResponseMessage(from > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK) { Content = new ByteArrayContent(content[(int)from..]) };
        if (from > 0) response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, content.Length - 1, content.Length);

        return Task.FromResult(response);
    }
}
