using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Ai;

/// <summary>How far one model's download has got.</summary>
/// <param name="Model">The model.</param>
/// <param name="Received">How many bytes are on disk.</param>
/// <param name="Failure">Why the last download failed; <see langword="null"/> while it goes well.</param>
internal sealed record ModelDownload(AiModel Model, long Received, string? Failure = null)
{
    /// <summary>Whether every byte is on disk.</summary>
    public bool Complete => Failure is null && Received >= Model.Size;
}

/// <summary>
/// Keeps the AI models under <c>&lt;folder&gt;/&lt;version&gt;/&lt;file&gt;</c>, downloading each on first use.
/// A download goes to a <c>.part</c> file first and carries on from where it stopped; the whole file is checked against the model's SHA-256 before it is used, and a mismatch is deleted.
/// One download runs at a time.
/// </summary>
/// <param name="folder">The models folder; created on first download.</param>
/// <param name="http">Downloads the files.</param>
/// <param name="logger">Receives model names and failures.</param>
internal sealed class ModelStore(string folder, HttpClient http, ILogger<ModelStore> logger)
{
    private const int BufferSize = 1024 * 1024;

    private readonly SemaphoreSlim gate = new(1, 1);

    /// <summary>The models folder.</summary>
    public string Folder { get; } = folder;

    /// <summary>Raised as a download goes on, and when it completes or fails, on the downloading thread.</summary>
    public event Action<ModelDownload>? Progress;

    /// <summary>Builds <c>&lt;data home&gt;/astardev-photomanager/models</c>; nothing is created on disk.</summary>
    /// <param name="xdgDataHome">The <c>XDG_DATA_HOME</c> value. Null, empty or white space means unset.</param>
    /// <param name="homeDirectory">The user's home folder, used with <c>.local/share</c> when <paramref name="xdgDataHome"/> is unset.</param>
    public static string DefaultFolder(string? xdgDataHome, string homeDirectory)
        => Path.Combine(string.IsNullOrWhiteSpace(xdgDataHome) ? Path.Combine(homeDirectory, ".local", "share") : xdgDataHome, "astardev-photomanager", "models");

    /// <summary>Where <paramref name="model"/> is kept once downloaded.</summary>
    public string PathOf(AiModel model) => Path.Combine(Folder, model.Version, model.FileName);

    /// <summary>Whether <paramref name="model"/> is downloaded and checked.</summary>
    public bool IsDownloaded(AiModel model) => File.Exists(PathOf(model));

    /// <summary>How many bytes of <paramref name="model"/> are on disk: all of them once downloaded, otherwise those of an unfinished download.</summary>
    public long Received(AiModel model)
    {
        if (IsDownloaded(model)) return model.Size;

        var part = new FileInfo(PartOf(model));

        return part.Exists ? part.Length : 0;
    }

    /// <summary>Downloads <paramref name="model"/> unless it is on disk already, carrying on from an unfinished download, and checks it.</summary>
    /// <returns>The model's path; or why it could not be downloaded or did not match its checksum. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<string, string>> EnsureAsync(AiModel model, CancellationToken cancellationToken)
    {
        var path = PathOf(model);
        if (File.Exists(path)) return new Ok<string, string>(path);

        await gate.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(path)) return new Ok<string, string>(path);

            var downloaded = await DownloadAsync(model, cancellationToken);
            if (downloaded is Fail<Unit, string> failed)
            {
                AiLog.DownloadFailed(logger, model.Name, failed.Error);
                Progress?.Invoke(new ModelDownload(model, Received(model), failed.Error));

                return new Fail<string, string>(failed.Error);
            }

            File.Move(PartOf(model), path, overwrite: true);
            AiLog.Downloaded(logger, model.Name);
            Progress?.Invoke(new ModelDownload(model, model.Size));

            return new Ok<string, string>(path);
        }
        finally
        {
            _ = gate.Release();
        }
    }

    private string PartOf(AiModel model) => PathOf(model) + ".part";

    private async Task<Result<Unit, string>> DownloadAsync(AiModel model, CancellationToken cancellationToken)
    {
        var part = PartOf(model);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(part)!);
        var received = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (received < model.Size)
        {
            if (await Try.RunAsync(token => FetchAsync(model, part, received, token), cancellationToken) is Failure<Unit> { Exception: var exception })
            {
                return $"{model.Name} could not be downloaded ({exception.Message}). Check the internet connection; the download carries on from where it stopped.";
            }
        }

        if (await Sha256Async(part, cancellationToken) == model.Sha256) return Unit.Instance;

        File.Delete(part);

        return $"{model.Name} did not match its checksum, so it was deleted; it is downloaded again next time.";
    }

    private async Task<Unit> FetchAsync(AiModel model, string part, long received, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, model.Source);
        if (received > 0) request.Headers.Range = new RangeHeaderValue(received, null);

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable) return Unit.Instance;

        _ = response.EnsureSuccessStatusCode();

        // A server that ignores the range sends the whole file again.
        var append = received > 0 && response.StatusCode == HttpStatusCode.PartialContent;
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var target = new FileStream(part, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
        var done = append ? received : 0;
        var buffer = new byte[BufferSize];
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            done += read;
            Progress?.Invoke(new ModelDownload(model, done));
        }

        return Unit.Instance;
    }

    private static async Task<string> Sha256Async(string path, CancellationToken cancellationToken)
    {
        await using var file = File.OpenRead(path);

        return Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancellationToken));
    }
}
