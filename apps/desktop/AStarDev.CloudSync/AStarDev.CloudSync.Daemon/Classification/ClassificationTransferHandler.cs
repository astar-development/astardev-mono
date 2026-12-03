using AStarDev.CloudSync.Classification;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Moves the classification export file over IPC in parts that fit a frame. It holds one export and one upload at a time; starting another replaces it.</summary>
/// <param name="transfer">Builds and applies the file.</param>
/// <param name="logger">Reports a refused import.</param>
internal sealed class ClassificationTransferHandler(IClassificationTransfer transfer, ILogger<ClassificationTransferHandler> logger)
{
    private const int MaxParts = ClassificationTransferLimits.MaxImportSize / ClassificationTransferLimits.PartSize;

    private readonly Lock gate = new();
    private Held? export;
    private Upload? upload;
    private (Guid Id, ClassificationImportSummaryView View)? imported;

    /// <summary>Returns the asked part of the export, building the file for part zero.</summary>
    public async Task<Result<ClassificationExportPartView, IpcError>> ExportAsync(ExportClassification query, CancellationToken cancellationToken)
    {
        if (query.Part == 0)
        {
            var built = await transfer.ExportAsync(cancellationToken);
            if (built is Fail<byte[], ClassificationError> fail) return Unavailable(ClassificationErrorMessages.Describe(fail.Error, "exported", "classification terms"));

            lock (gate) export = new Held(query.ExportId, ((Ok<byte[], ClassificationError>)built).Value);
        }

        lock (gate)
        {
            if (export is not { } held || held.Id != query.ExportId) return Unavailable("The export is no longer available. Start it again.");

            var parts = ClassificationTransferLimits.PartsOf(held.File.Length);
            if (query.Part < 0 || query.Part >= parts) return Unavailable("The export has no such part.");

            var start = query.Part * ClassificationTransferLimits.PartSize;
            var content = held.File[start..Math.Min(start + ClassificationTransferLimits.PartSize, held.File.Length)];
            if (query.Part == parts - 1) export = null;

            return new Ok<ClassificationExportPartView, IpcError>(new ClassificationExportPartView(content, parts));
        }
    }

    /// <summary>Takes one part of an upload and imports the file once the last has arrived.</summary>
    public async Task<Result<CommandResult, IpcError>> ImportAsync(ImportClassification command, CancellationToken cancellationToken)
    {
        if (command.Parts is < 1 or > MaxParts || command.Part < 0 || command.Part >= command.Parts || command.Content.Length > ClassificationTransferLimits.PartSize)
        {
            return Answer(CommandOutcome.ValidationError, "The file is too large or was sent wrongly.");
        }

        byte[] file;
        lock (gate)
        {
            if (command.Part == 0) upload = new Upload(command.ImportId, command.Parts);
            if (upload is not { } current || current.Id != command.ImportId || current.Parts != command.Parts || current.Received != command.Part)
            {
                return Answer(CommandOutcome.Rejected, "The import was interrupted. Start it again.");
            }

            current.Content.Write(command.Content);
            current.Received++;
            if (current.Received < current.Parts) return Answer(CommandOutcome.Accepted);

            file = current.Content.ToArray();
            upload = null;
        }

        return await transfer.ImportAsync(file, cancellationToken) switch
        {
            Ok<ClassificationImportSummary, ClassificationError> done => Remember(command.ImportId, done.Value),
            Fail<ClassificationImportSummary, ClassificationError> fail => Refuse(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    /// <summary>Returns what the latest import changed.</summary>
    public Result<ClassificationImportSummaryView, IpcError> Summary(GetClassificationImportSummary query)
    {
        lock (gate)
        {
            return imported is { } latest && latest.Id == query.ImportId
                ? new Ok<ClassificationImportSummaryView, IpcError>(latest.View)
                : new Fail<ClassificationImportSummaryView, IpcError>(new HandlerFailed("The result of that import is no longer available."));
        }
    }

    private Ok<CommandResult, IpcError> Remember(Guid importId, ClassificationImportSummary summary)
    {
        lock (gate) imported = (importId, new ClassificationImportSummaryView(summary.CategoriesAdded, summary.TermsChanged));

        return Answer(CommandOutcome.Accepted);
    }

    private Ok<CommandResult, IpcError> Refuse(ClassificationError error)
    {
        var message = ClassificationErrorMessages.Describe(error, "imported", "classification terms");
        DaemonLog.ClassificationCommandRefused(logger, message, ErrorInfo.CodeOf(error.Value));

        return Answer(error.Value is InvalidImportFile ? CommandOutcome.ValidationError : CommandOutcome.Rejected, message);
    }

    private static Ok<CommandResult, IpcError> Answer(CommandOutcome outcome, string? message = null) => new(new CommandResult(outcome, message));

    private static Fail<ClassificationExportPartView, IpcError> Unavailable(string message) => new(new HandlerFailed(message));

    private sealed record Held(Guid Id, byte[] File);

    private sealed class Upload(Guid id, int parts)
    {
        public Guid Id { get; } = id;

        public int Parts { get; } = parts;

        public int Received { get; set; }

        public MemoryStream Content { get; } = new();
    }
}
