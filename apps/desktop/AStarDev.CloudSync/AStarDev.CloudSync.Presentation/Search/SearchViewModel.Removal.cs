using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Application;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.Presentation.Search;

/// <summary>Removing the chosen copies: the user asks, confirms, and the daemon moves them to the trash and says what happened to each.</summary>
internal sealed partial class SearchViewModel
{
    private DuplicateRemovalSupport? support;
    private RemoveDuplicateCopies? pendingRemoval;
    private IReadOnlyList<string> removalResults = [];

    /// <summary>True when the daemon can move files to the trash on this machine; false until it has said so.</summary>
    public bool CanRemove => support == DuplicateRemovalSupport.Available;

    /// <summary>Why copies cannot be removed here; <see langword="null"/> when they can, or before the daemon has said.</summary>
    public string? RemovalUnavailableText => support is { } known && known != DuplicateRemovalSupport.Available
        ? localisation.Get(LocalisationKey.From($"Duplicates.Unavailable.{known}"))
        : null;

    /// <summary>Label of the button that asks to remove the chosen copies.</summary>
    public string RemoveLabel => localisation.Get(DuplicatesText.Remove);

    /// <summary>Label of the button that confirms the removal.</summary>
    public string ConfirmRemovalLabel => localisation.Get(DuplicatesText.Remove_Yes);

    /// <summary>Label of the button that abandons the removal.</summary>
    public string CancelRemovalLabel => localisation.Get(DuplicatesText.Remove_No);

    /// <summary>True while waiting for the user to confirm or cancel a removal.</summary>
    public bool IsConfirmingRemoval => pendingRemoval is not null;

    /// <summary>The question shown while <see cref="IsConfirmingRemoval"/>: how many files, their size, and that the cloud copies go too; empty otherwise.</summary>
    public string RemovalConfirmationText
    {
        get
        {
            if (pendingRemoval is not { } pending) return string.Empty;

            var count = pending.Groups.Sum(group => group.ItemIds.Count);
            var bytes = pending.Groups.Sum(group => group.Size * group.ItemIds.Count);

            return localisation.FormatCount(DuplicatesText.Remove_Confirm, count, ("count", culture.FormatNumber(count)), ("size", culture.FormatBytes(bytes)));
        }
    }

    /// <summary>What the last removal did to each file, worded for the user.</summary>
    public IReadOnlyList<string> RemovalResults
    {
        get => removalResults;
        private set => SetProperty(ref removalResults, value);
    }

    /// <summary>Runs <see cref="RequestRemoval"/>.</summary>
    public IRelayCommand RequestRemovalCommand { get; }

    /// <summary>Runs <see cref="ConfirmRemovalAsync"/>.</summary>
    public IAsyncRelayCommand ConfirmRemovalCommand { get; }

    /// <summary>Drops the question without removing anything.</summary>
    public IRelayCommand CancelRemovalCommand { get; }

    /// <summary>Asks the user to confirm removing the chosen copies. Nothing is sent here. Asks nothing when removal is unavailable or no copy is chosen.</summary>
    public void RequestRemoval()
    {
        if (!CanRemove) return;

        DuplicateRemovalGroup[] groups = [.. Groups
            .Select(group => (group.Group, Chosen: group.Copies.Where(copy => copy.IsSelected).Select(copy => copy.ItemId).ToList()))
            .Where(group => group.Chosen.Count > 0)
            .Select(group => new DuplicateRemovalGroup(group.Group.AccountId, group.Group.Size, group.Group.Hash, group.Chosen))];

        AskToRemove(groups.Length == 0 ? null : new RemoveDuplicateCopies(Guid.NewGuid(), groups));
    }

    /// <summary>
    /// Sends the confirmed removal, shows what happened to each file and reads the groups again. A refusal lands in <see cref="ErrorMessage"/>.
    /// Does nothing when nothing awaits confirmation, so confirming twice sends once.
    /// </summary>
    /// <param name="cancellationToken">Cancelling abandons the wait; the daemon may still finish the removal.</param>
    public async Task ConfirmRemovalAsync(CancellationToken cancellationToken)
    {
        if (pendingRemoval is not { } command) return;

        AskToRemove(null);
        await using (var client = createClient())
        {
            switch (await client.ConnectAsync(cancellationToken).MapErrorAsync(ConnectFailure.From).BindAsync(async Task<Result<CommandResult, ConnectFailure>> (_) => await client.SendAsync(command, cancellationToken).MapErrorAsync(ConnectFailure.From)))
            {
                case Ok<CommandResult, ConnectFailure> { Value.Outcome: CommandOutcome.Accepted }:
                    break;
                case Ok<CommandResult, ConnectFailure> refused:
                    ErrorMessage = refused.Value.Message ?? PresentationConstants.RequestRejectedText;

                    return;
                case Fail<CommandResult, ConnectFailure> fail:
                    ErrorMessage = fail.Error.Message;

                    return;
            }
        }

        switch (await QueryAsync(new GetDuplicateRemoval(command.RemovalId), cancellationToken))
        {
            case Ok<DuplicateRemovalView, ConnectFailure> done:
                RemovalResults = [.. done.Value.Copies.Select(Describe)];
                break;
            case Fail<DuplicateRemovalView, ConnectFailure> fail:
                ErrorMessage = fail.Error.Message;
                break;
        }

        await OpenAsync(cancellationToken);
        await LoadGroupsAsync(appliedGroups, cancellationToken);
    }

    private async Task ReadRemovalSupportAsync(CancellationToken cancellationToken)
    {
        if (await QueryAsync(new GetDuplicateRemovalSupport(), cancellationToken) is Ok<DuplicateRemovalSupportView, ConnectFailure> ok) support = ok.Value.Support;

        OnPropertyChanged(nameof(CanRemove));
        OnPropertyChanged(nameof(RemovalUnavailableText));
    }

    private string Describe(DuplicateCopyRemovalView copy)
        => localisation.Format(LocalisationKey.From($"Duplicates.Result.{copy.Outcome}"), ("name", copy.Path.Length == 0 ? copy.ItemId.ToString() : copy.Path[(copy.Path.LastIndexOf('/') + 1)..]), ("detail", copy.Detail ?? string.Empty));

    private void AskToRemove(RemoveDuplicateCopies? command)
    {
        pendingRemoval = command;
        OnPropertyChanged(nameof(IsConfirmingRemoval));
        OnPropertyChanged(nameof(RemovalConfirmationText));
    }
}
