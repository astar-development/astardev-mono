using System.Net;
using System.Text;
using System.Text.Json;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

/// <summary>Stands in for wallhaven.cc: serves search pages, wallpaper tags and image bytes from memory and records every request. Never touches the network.</summary>
internal sealed class FakeWallhaven : HttpMessageHandler
{
    public const string BaseUrl = "https://wallhaven.example.test/";

    private readonly Dictionary<int, string> pages = [];
    private readonly Dictionary<string, string> tags = [];

    public List<Uri> Requests { get; } = [];

    public IEnumerable<int> SearchedPages => Requests.Where(uri => uri.AbsolutePath == "/api/v1/search").Select(uri => int.Parse(uri.Query.Split("page=")[1], System.Globalization.CultureInfo.InvariantCulture));

    public static string ImageUrl(string wallpaperId) => $"https://images.example.test/full/{wallpaperId}.jpg";

    public FakeWallhaven WithPage(int page, int total, int lastPage, params string[] wallpaperIds)
    {
        pages[page] = JsonSerializer.Serialize(new
        {
            data = wallpaperIds.Select(id => new { id, file_type = "image/jpeg", path = ImageUrl(id) }),
            meta = new { current_page = page, last_page = lastPage, per_page = 24, total }
        });

        return this;
    }

    public FakeWallhaven WithTags(string wallpaperId, params (long Id, string Name, string Category)[] wallpaperTags)
    {
        tags[wallpaperId] = JsonSerializer.Serialize(new { data = new { id = wallpaperId, tags = wallpaperTags.Select(tag => new { id = tag.Id, name = tag.Name, category = tag.Category }) } });

        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        Requests.Add(uri);
        var path = uri.AbsolutePath;
        var body = path switch
        {
            "/api/v1/search" => pages.GetValueOrDefault(int.Parse(uri.Query.Split("page=")[1], System.Globalization.CultureInfo.InvariantCulture)),
            _ when path.StartsWith("/api/v1/w/", StringComparison.Ordinal) => tags.GetValueOrDefault(path["/api/v1/w/".Length..]),
            "/search" => "<!DOCTYPE html><html><body>Wallhaven's web search page</body></html>",
            _ => "image-bytes"
        };

        static string MediaType(string path) => path switch
        {
            "/search" => "text/html",
            _ when path.StartsWith("/api/", StringComparison.Ordinal) => "application/json",
            _ => "image/jpeg"
        };

        return Task.FromResult(body is null
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, MediaType(path)) });
    }
}
