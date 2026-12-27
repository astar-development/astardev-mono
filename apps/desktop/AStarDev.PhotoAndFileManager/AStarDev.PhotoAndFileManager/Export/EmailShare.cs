using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Wallpaper;

namespace AStarDev.PhotoAndFileManager.Export;

/// <summary>Photos exported for an email, waiting to be attached.</summary>
/// <param name="Subject">The email's subject.</param>
/// <param name="Files">The exported files' full paths.</param>
/// <param name="Bytes">Their total size.</param>
/// <param name="Skipped">The photos not exported, with why.</param>
internal sealed record EmailDraft(string Subject, IReadOnlyList<string> Files, long Bytes, IReadOnlyList<ExportSkip> Skipped)
{
    /// <summary>Whether the files are bigger than most email accepts, so the user is asked first.</summary>
    public bool TooBig => Bytes > EmailShare.WarnBytes;
}

/// <summary>
/// Shares photos by email: exports them to a folder of their own under <paramref name="folder"/>, then opens the default email client
/// with the files attached through <c>xdg-email</c>.
/// </summary>
/// <param name="exporter">Exports the photos.</param>
/// <param name="runner">Runs <c>xdg-email</c>.</param>
/// <param name="folder">Where drafts' files are written; each draft gets a new folder inside it.</param>
internal sealed class EmailShare(PhotoExporter exporter, IProcessRunner runner, string folder)
{
    /// <summary>Above this total size the user is warned before the email client opens: 20 MB.</summary>
    public const long WarnBytes = 20L * 1024 * 1024;

    /// <summary>The folder drafts are written under unless told otherwise.</summary>
    public static string DefaultFolder => Path.Combine(Path.GetTempPath(), "astardev-photo-manager-email");

    /// <summary>The arguments that open the email client with <paramref name="files"/> attached.</summary>
    /// <param name="subject">The subject.</param>
    /// <param name="files">The files' full paths.</param>
    /// <returns>The arguments for <c>xdg-email</c>.</returns>
    public static IReadOnlyList<string> Arguments(string subject, IEnumerable<string> files) => ["--utf8", "--subject", subject, .. files.SelectMany(file => new[] { "--attach", file })];

    /// <summary>Exports <paramref name="photos"/> for an email with <paramref name="options"/>, ignoring its destination, zip and folders.</summary>
    /// <returns>The draft; or why nothing could be written.</returns>
    // shortcut: drafts stay in the temporary folder for the email client to read; the system clears it, add a sweep if it grows.
    public async Task<Result<EmailDraft, string>> PrepareAsync(IReadOnlyList<Photo> photos, string subject, ExportOptions options, CancellationToken cancellationToken)
    {
        var destination = Path.Combine(folder, Guid.NewGuid().ToString("N"));

        return (await exporter.ExportAsync(photos, options with { Destination = destination, ZipName = null, KeepFolders = false }, null, cancellationToken))
            .Map(result => new EmailDraft(subject, [.. result.Written.Select(name => Path.Combine(destination, name))], result.Bytes, result.Skipped));
    }

    /// <summary>Opens the default email client with the draft's files attached.</summary>
    /// <returns><see cref="Unit"/>; or why <c>xdg-email</c> failed.</returns>
    public Task<Result<Unit, string>> SendAsync(EmailDraft draft, CancellationToken cancellationToken) => runner.RunAsync("xdg-email", Arguments(draft.Subject, draft.Files), cancellationToken);
}
