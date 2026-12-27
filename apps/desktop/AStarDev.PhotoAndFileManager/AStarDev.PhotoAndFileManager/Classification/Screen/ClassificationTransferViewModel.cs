using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Classification.Transfer;
using AStarDev.PhotoAndFileManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Classification.Screen;

/// <summary>The Export and Import buttons of the Classifications screen. Neither starts a reclassify.</summary>
/// <param name="transfer">Writes and checks the vocabulary.</param>
/// <param name="savePicker">Asks where to save.</param>
/// <param name="openPicker">Asks which file to import.</param>
/// <param name="localisation">The texts.</param>
internal sealed partial class ClassificationTransferViewModel(ClassificationTransfer transfer, ISaveFilePicker savePicker, IOpenFilePicker openPicker, LocalisationService localisation) : ObservableObject
{
    /// <summary>The largest file that is imported, in bytes.</summary>
    public const long LargestImport = 64 * 1024 * 1024;

    private const string SuggestedName = "classifications.json";

    /// <summary>Raised after a file was imported, or an import stopped after its file was accepted.</summary>
    public event Action? Changed;

    /// <summary>How the last export or import went; empty before one.</summary>
    [ObservableProperty]
    public partial string MessageText { get; private set; } = string.Empty;

    /// <summary>Saves every category, term and suggestion to a file the user chooses.</summary>
    [RelayCommand]
    private async Task ExportAsync(CancellationToken cancellationToken)
    {
        if (await savePicker.PickSaveFileAsync(localisation.Get(ClassificationsText.ExportTitle), SuggestedName, cancellationToken) is not { } path) return;

        MessageText = localisation.Get(ClassificationsText.ExportWorking);
        // The export scans every path, which blocks the thread it runs on.
        MessageText = await Task.Run(async () => (await (await transfer.ExportAsync(cancellationToken)).MapError(localisation.Describe).BindAsync(file => SaveAsync(path, file, cancellationToken)))
            .Match(_ => localisation.Format(ClassificationsText.ExportDone, ("path", path)), reason => reason), cancellationToken);
    }

    /// <summary>Imports the categories and terms of a file the user chooses.</summary>
    [RelayCommand]
    private async Task ImportAsync(CancellationToken cancellationToken)
    {
        if (await openPicker.PickOpenFileAsync(localisation.Get(ClassificationsText.ImportTitle), cancellationToken) is not { } path) return;

        MessageText = localisation.Get(ClassificationsText.ImportWorking);
        var stopped = false;
        var imported = await Task.Run(() => ReadAsync(path, cancellationToken).BindAsync(async Task<Result<ClassificationImportSummary, string>> (file) => (await transfer.ImportAsync(file, cancellationToken)).MapError(error =>
        {
            stopped = error.Reason != ClassificationFailure.InvalidImportFile;

            return localisation.Describe(error);
        })), cancellationToken);
        _ = imported.Tap(summary =>
        {
            MessageText = localisation.Format(ClassificationsText.ImportDone, ("categories", summary.CategoriesAdded), ("terms", summary.TermsChanged));
        }, reason => MessageText = reason);
        // Categories and terms are stored one after the other, so an import that stopped halfway changed something too.
        if (stopped || imported is Ok<ClassificationImportSummary, string>) Changed?.Invoke();
    }

    // Written beside the file first, so a failure leaves an older export as it was.
    private async Task<Result<Unit, string>> SaveAsync(string path, byte[] file, CancellationToken cancellationToken)
    {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            return (await Try.RunAsync(async token =>
            {
                await File.WriteAllBytesAsync(temporary, file, token);
                File.Move(temporary, path, true);

                return Unit.Instance;
            }, cancellationToken)).ToResult(exception => localisation.Format(ClassificationsText.ExportFailed, ("path", path), ("reason", exception.Message)));
        }
        finally
        {
            _ = Try.Run(() =>
            {
                File.Delete(temporary);

                return Unit.Instance;
            });
        }
    }

    private async Task<Result<byte[], string>> ReadAsync(string path, CancellationToken cancellationToken)
        => (await Try.RunAsync(async token => new FileInfo(path).Length > LargestImport ? null : await File.ReadAllBytesAsync(path, token), cancellationToken))
            .ToResult(exception => localisation.Format(ClassificationsText.ImportUnreadable, ("path", path), ("reason", exception.Message)))
            .Bind(Result<byte[], string> (file) => file is null ? localisation.Format(ClassificationsText.ImportTooLarge, ("path", path)) : file);
}
