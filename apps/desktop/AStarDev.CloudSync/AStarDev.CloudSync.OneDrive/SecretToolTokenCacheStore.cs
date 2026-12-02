using System.Diagnostics;
using System.Text;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>Keeps the token cache in the freedesktop Secret Service through the <c>secret-tool</c> CLI. There is no file fallback: when the keyring is unavailable, the call fails.</summary>
internal sealed class SecretToolTokenCacheStore(string executable = "secret-tool") : ITokenCacheStore
{
    private const string Unavailable = "The Secret Service keyring is unavailable, so the OneDrive sign-in cannot be stored. Start a keyring (for example gnome-keyring or KWallet) and install libsecret's secret-tool. Tokens are never written to a file.";

    private const int ChunkSize = 4096;

    private static readonly string[] Attributes = ["service", "astardev-cloudsync", "account", "onedrive"];

    /// <inheritdoc/>
    /// <remarks>The cache is read from chunk entries 0, 1, 2 and so on until one is missing. No chunk 0, including an old unchunked entry, means nothing stored, so it only costs one fresh sign-in. Text that is not valid base64 is <see cref="CorruptTokenCache"/>.</remarks>
    public async Task<Result<LoadedTokenCache, ProviderError>> LoadAsync(CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        for (var index = 0; ; index++)
        {
            var run = await RunAsync(["lookup", .. ChunkAttributes(index)], string.Empty, cancellationToken).ConfigureAwait(false);

            switch (run.ToResult(AuthenticationErrors.From))
            {
                case Ok<ToolRun, ProviderError> { Value.ExitCode: 0 } ok:
                    text.Append(ok.Value.StdOut.Trim());
                    continue;
                case Ok<ToolRun, ProviderError> { Value: { ExitCode: 1, StdErr: "" } }:
                    return new Ok<LoadedTokenCache, ProviderError>(Decode(text.ToString()));
                default:
                    return new Fail<LoadedTokenCache, ProviderError>(new AuthenticationFailed(Unavailable));
            }
        }
    }

    /// <inheritdoc/>
    /// <remarks>Every earlier entry is cleared first, then the base64 text is stored in chunks small enough for one Secret Service entry. A failure part way leaves an incomplete cache that the next load reports as <see cref="CorruptTokenCache"/>.</remarks>
    public async Task<Result<Unit, ProviderError>> SaveAsync(byte[] cache, CancellationToken cancellationToken)
    {
        var cleared = await ClearAsync(cancellationToken).ConfigureAwait(false);
        if (cleared is Fail<Unit, ProviderError>) return cleared;

        var text = Convert.ToBase64String(cache);
        for (var index = 0; index * ChunkSize < text.Length; index++)
        {
            var chunk = text.Substring(index * ChunkSize, Math.Min(ChunkSize, text.Length - index * ChunkSize));
            var run = await RunAsync(["store", "--label=AStarDev CloudSync OneDrive", .. ChunkAttributes(index)], chunk, cancellationToken).ConfigureAwait(false);

            if (run.ToResult(AuthenticationErrors.From) is not Ok<ToolRun, ProviderError> { Value.ExitCode: 0 }) return new Fail<Unit, ProviderError>(new AuthenticationFailed(Unavailable));
        }

        return new Ok<Unit, ProviderError>(Unit.Instance);
    }

    /// <inheritdoc/>
    /// <remarks>Exit code 1 with nothing on stderr means there was no entry, which counts as cleared.</remarks>
    public async Task<Result<Unit, ProviderError>> ClearAsync(CancellationToken cancellationToken)
    {
        var run = await RunAsync(["clear", .. Attributes], string.Empty, cancellationToken).ConfigureAwait(false);

        return run.ToResult(AuthenticationErrors.From) switch
        {
            Ok<ToolRun, ProviderError> { Value.ExitCode: 0 } => new Ok<Unit, ProviderError>(Unit.Instance),
            Ok<ToolRun, ProviderError> { Value: { ExitCode: 1, StdErr: "" } } => new Ok<Unit, ProviderError>(Unit.Instance),
            _ => new Fail<Unit, ProviderError>(new AuthenticationFailed(Unavailable))
        };
    }

    private static string[] ChunkAttributes(int index) => [.. Attributes, "chunk", index.ToString(System.Globalization.CultureInfo.InvariantCulture)];

    private static LoadedTokenCache Decode(string text)
        => Try.Run(() => Convert.FromBase64String(text.Trim())).Match(LoadedTokenCache (cache) => new StoredTokenCache(cache), exception => new CorruptTokenCache(exception.Message));

    /// <summary>The started process, or a failure carrying an <see cref="InvalidOperationException"/> with a help link when the operating system started nothing.</summary>
    /// <param name="started">The result of <see cref="Process.Start(ProcessStartInfo)"/>, which is <c>null</c> when no process was started.</param>
    /// <param name="executable">The tool name used in the failure message.</param>
    internal static Exceptional<Process> Started(Process? started, string executable)
        => Option.FromNullable(started).Match(process => Exceptional.Success(process), () => Exceptional.Failure<Process>(new InvalidOperationException($"{executable} did not start.").WithHelpLink(OneDriveErrorCodes.SecretToolDidNotStart)));

    private Task<Exceptional<ToolRun>> RunAsync(string[] arguments, string stdin, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Try.Run(() => Process.Start(StartInfo(arguments)))
            .Bind(started => Started(started, executable))
            .BindAsync(process => Try.RunAsync(token => ExchangeAsync(process, stdin, token), cancellationToken));
    }

    private ProcessStartInfo StartInfo(string[] arguments)
    {
        var info = new ProcessStartInfo(executable) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);

        return info;
    }

    private static async Task<ToolRun> ExchangeAsync(Process started, string stdin, CancellationToken cancellationToken)
    {
        using var process = started;
        using var killOnCancel = cancellationToken.Register(() => process.Kill());
        await process.StandardInput.WriteAsync(stdin).ConfigureAwait(false);
        process.StandardInput.Close();
        var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        return new ToolRun(process.ExitCode, await stdout.ConfigureAwait(false), await stderr.ConfigureAwait(false));
    }

    private sealed record ToolRun(int ExitCode, string StdOut, string StdErr);
}
