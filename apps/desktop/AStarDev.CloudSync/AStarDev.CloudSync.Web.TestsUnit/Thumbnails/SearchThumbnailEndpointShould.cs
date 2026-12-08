using AStarDev.CloudSync.Web.Thumbnails;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Thumbnails;

public sealed class SearchThumbnailEndpointShould
{
    private static CancellationToken Token => Xunit.TestContext.Current.CancellationToken;

    [Fact]
    public async Task stream_a_supported_local_image()
    {
        var path = Path.Combine(Path.GetTempPath(), $"cloud-sync-{Guid.NewGuid():N}.png");
        byte[] expected = [137, 80, 78, 71, 13, 10, 26, 10];
        await File.WriteAllBytesAsync(path, expected, Token);

        try
        {
            var result = await SearchThumbnailEndpoint.GetAsync(path, Token);
            using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
            var context = new DefaultHttpContext { RequestServices = services };
            await using var body = new MemoryStream();
            context.Response.Body = body;

            await result.ExecuteAsync(context);

            context.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
            context.Response.ContentType.ShouldBe("image/png");
            body.ToArray().ShouldBe(expected);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task not_serve_an_unsupported_or_missing_file()
    {
        var unsupported = Path.Combine(Path.GetTempPath(), $"cloud-sync-{Guid.NewGuid():N}.txt");
        var missing = Path.Combine(Path.GetTempPath(), $"cloud-sync-{Guid.NewGuid():N}.jpg");

        foreach (var path in new[] { unsupported, missing })
        {
            var result = await SearchThumbnailEndpoint.GetAsync(path, Token);
            using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
            var context = new DefaultHttpContext { RequestServices = services };

            await result.ExecuteAsync(context);

            context.Response.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        }
    }

    [Fact]
    public async Task reject_a_local_image_larger_than_the_thumbnail_limit()
    {
        var path = Path.Combine(Path.GetTempPath(), $"cloud-sync-{Guid.NewGuid():N}.jpg");
        await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            file.SetLength(50L * 1024 * 1024 + 1);
        }

        try
        {
            var result = await SearchThumbnailEndpoint.GetAsync(path, Token);
            using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
            var context = new DefaultHttpContext { RequestServices = services };

            await result.ExecuteAsync(context);

            context.Response.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData((int)FileAttributes.Offline)]
    [InlineData(0x00040000)]
    [InlineData(0x00400000)]
    public void identify_files_that_must_not_be_read(int attributes)
        => SearchThumbnailEndpoint.IsOnlineOnly((FileAttributes)attributes).ShouldBeTrue();
}
