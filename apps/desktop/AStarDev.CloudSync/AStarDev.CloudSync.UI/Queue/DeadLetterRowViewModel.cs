using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Localisation;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.UI.Queue;

/// <summary>One dead-lettered operation as text, with the Retry and Ignore buttons. Every value comes from the daemon's <see cref="DeadLetterView"/>; the only work done here is wording and formatting.</summary>
/// <remarks>Words the operation for display and wires its buttons to the screen.</remarks>
/// <param name="view">What the daemon reported.</param>
/// <param name="localisation">Supplies every text.</param>
/// <param name="culture">Formats the date and time.</param>
/// <param name="queue">Performs the decision when a button is pressed.</param>
internal sealed class DeadLetterRowViewModel(DeadLetterView view, ILocalisationService localisation, ICultureService culture, QueueViewModel queue)
{

    /// <summary>The daemon's identity for the operation, as sent back in the decision.</summary>
    public Guid OperationId { get; } = view.OperationId;

    /// <summary>What the operation does, in words.</summary>
    public string TypeText { get; } = localisation.Get(LocalisationKey.From($"Queue.DeadLetters.Type.{view.Type}"));

    /// <summary>The item acted on, by the daemon's identity; the daemon does not report the path.</summary>
    public string ItemText { get; } = localisation.Format(QueueText.DeadLetters_Item, ("id", view.ItemId));

    /// <summary>How many times the daemon tried before giving up.</summary>
    public string AttemptsText { get; } = localisation.Format(QueueText.DeadLetters_Attempts, ("count", view.Attempts));

    /// <summary>Why the last attempt failed, or a note that no reason was recorded.</summary>
    public string ErrorText { get; } = view.LastError ?? localisation.Get(QueueText.DeadLetters_NoError);

    /// <summary>The day the operation was queued, in the culture's format.</summary>
    public string DateText { get; } = culture.FormatDate(view.CreatedUtc);

    /// <summary>The time the operation was queued, in the culture's format.</summary>
    public string TimeText { get; } = culture.FormatTime(view.CreatedUtc);

    /// <summary>Asks the daemon to try the operation again.</summary>
    public IAsyncRelayCommand RetryCommand { get; } = new AsyncRelayCommand(cancellationToken => queue.RetryAsync(view.OperationId, cancellationToken));

    /// <summary>Asks the daemon to drop the operation.</summary>
    public IAsyncRelayCommand IgnoreCommand { get; } = new AsyncRelayCommand(cancellationToken => queue.IgnoreAsync(view.OperationId, cancellationToken));
}
