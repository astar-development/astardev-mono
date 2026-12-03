using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Connection;
using AStarDev.CloudSync.UI.Exports;
using AStarDev.CloudSync.UI.Localisation;
using AStarDev.CloudSync.UI.Platform;
using AStarDev.CloudSync.UI.Presentation;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.UI.Classifications;

/// <summary>
/// The Export and Import buttons of the Classifications screen. Export saves the daemon's file where the user says; import sends the chosen file to the daemon, which checks all of it before changing anything. Neither starts a reclassify.
/// <see cref="Changed"/> is raised after an import, so the screen can read the terms again.
/// </summary>
internal sealed class ClassificationTransferViewModel : ViewModelBase
{
    private const string SuggestedName = "classifications.json";

    private readonly ILocalisationService localisation;
    private readonly Func<IIpcClient> createClient;
    private readonly ExportCommand exporter;
    private readonly IFilePicker picker;
    private string? errorMessage;

    /// <summary>Creates the buttons.</summary>
    /// <param name="localisation">Supplies every text.</param>
    /// <param name="createClient">Creates a fresh client per request; one client is one connection.</param>
    /// <param name="exporter">Asks where to save and writes the file.</param>
    /// <param name="picker">Asks which file to import.</param>
    public ClassificationTransferViewModel(ILocalisationService localisation, Func<IIpcClient> createClient, ExportCommand exporter, IFilePicker picker)
    {
        this.localisation = localisation;
        this.createClient = createClient;
        this.exporter = exporter;
        this.picker = picker;
        ExportCommand = new AsyncRelayCommand(ExportAsync);
        ImportCommand = new AsyncRelayCommand(ImportAsync);
    }

    /// <summary>Raised after the daemon imported a file.</summary>
    public event Action? Changed;

    /// <summary>Saves every category, term and suggestion to a file the user chooses.</summary>
    public IAsyncRelayCommand ExportCommand { get; }

    /// <summary>Imports the categories and terms of a file the user chooses.</summary>
    public IAsyncRelayCommand ImportCommand { get; }

    /// <summary>Label of the export button.</summary>
    public string ExportText => localisation.Get(ClassificationsText.Export);

    /// <summary>Label of the import button.</summary>
    public string ImportText => localisation.Get(ClassificationsText.Import);

    /// <summary>Why the last export or import failed, worded for the user. <see langword="null"/> after one that worked.</summary>
    public string? ErrorMessage
    {
        get => errorMessage;
        private set => SetProperty(ref errorMessage, value);
    }

    private async Task ExportAsync(CancellationToken cancellationToken)
        => ErrorMessage = await exporter.RunAsync(FetchAsync, SuggestedName, cancellationToken) is Fail<Unit, ConnectFailure> fail ? fail.Error.Message : null;

    private static async Task<Result<byte[], ConnectFailure>> FetchAsync(IIpcClient client, CancellationToken cancellationToken)
    {
        var exportId = Guid.NewGuid();
        using var file = new MemoryStream();
        var parts = 1;
        for (var part = 0; part < parts; part++)
        {
            var reply = await client.QueryAsync(new ExportClassification(exportId, part), cancellationToken).MapErrorAsync(ConnectFailure.From);
            if (reply is Fail<ClassificationExportPartView, ConnectFailure> fail) return new Fail<byte[], ConnectFailure>(fail.Error);

            var view = ((Ok<ClassificationExportPartView, ConnectFailure>)reply).Value;
            file.Write(view.Content);
            parts = view.Parts;
        }

        return new Ok<byte[], ConnectFailure>(file.ToArray());
    }

    private async Task ImportAsync(CancellationToken cancellationToken)
    {
        if (await picker.PickOpenFileAsync(localisation.Get(ClassificationsText.Import_Title), cancellationToken) is not { } path) return;

        switch (await ReadAsync(path, cancellationToken).BindAsync(file => SendAsync(file, cancellationToken)))
        {
            case Ok<Unit, ConnectFailure>:
                ErrorMessage = null;
                Changed?.Invoke();
                break;
            case Fail<Unit, ConnectFailure> fail:
                ErrorMessage = fail.Error.Message;
                break;
        }
    }

    private async Task<Result<byte[], ConnectFailure>> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var size = Try.Run(() => new FileInfo(path).Length).Match(length => length, _ => 0L);
        if (size > ClassificationTransferLimits.MaxImportSize) return new Fail<byte[], ConnectFailure>(new ConnectFailure(localisation.Format(ClassificationsText.Import_TooLarge, ("path", path))));

        return (await Try.RunAsync(token => File.ReadAllBytesAsync(path, token), cancellationToken))
            .ToResult(exception => new ConnectFailure(localisation.Format(ClassificationsText.Import_Unreadable, ("path", path), ("reason", exception.Message))));
    }

    private async Task<Result<Unit, ConnectFailure>> SendAsync(byte[] file, CancellationToken cancellationToken)
    {
        var importId = Guid.NewGuid();
        var parts = ClassificationTransferLimits.PartsOf(file.Length);
        Result<Unit, ConnectFailure> sent = new Ok<Unit, ConnectFailure>(Unit.Instance);
        for (var part = 0; part < parts && sent is Ok<Unit, ConnectFailure>; part++)
        {
            var content = file.Skip(part * ClassificationTransferLimits.PartSize).Take(ClassificationTransferLimits.PartSize).ToArray();
            sent = await ClassificationRequests.SendAsync(createClient, new ImportClassification(importId, part, parts, content), localisation.Get(ClassificationsText.Editor_Refused), cancellationToken);
        }

        return sent;
    }
}
