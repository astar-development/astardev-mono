using System.Text.RegularExpressions;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Localisation;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.Presentation.Queue;

/// <summary>One dead-lettered operation as text, with the Retry, Ignore and Details buttons. Every value comes from the daemon's <see cref="DeadLetterView"/>; the only work done here is wording and formatting.</summary>
/// <remarks>Words the operation for display and wires its buttons to the screen.</remarks>
/// <param name="view">What the daemon reported.</param>
/// <param name="localisation">Supplies every text.</param>
/// <param name="culture">Formats the date and time.</param>
/// <param name="queue">Performs the decision when a button is pressed.</param>
internal sealed partial class DeadLetterRowViewModel(DeadLetterView view, ILocalisationService localisation, ICultureService culture, QueueViewModel queue)
{
    private readonly Match recorded = RecordedError().Match(view.LastError ?? string.Empty);
    private AsyncRelayCommand? openLink;

    /// <summary>What the daemon reported, as given.</summary>
    public DeadLetterView View => view;

    /// <summary>The daemon's identity for the operation, as sent back in the decision.</summary>
    public Guid OperationId { get; } = view.OperationId;

    /// <summary>What the operation does, in words.</summary>
    public string TypeText { get; } = localisation.Get(LocalisationKey.From($"Queue.DeadLetters.Type.{view.Type}"));

    /// <summary>The item acted on, by the daemon's identity.</summary>
    public string ItemText { get; } = localisation.Format(QueueText.DeadLetters_Item, ("id", view.ItemId));

    /// <summary>Where the item is, relative to its sync root; empty when the daemon does not know the item.</summary>
    public string PathText { get; } = view.Path.Length == 0 ? string.Empty : localisation.Format(QueueText.DeadLetters_Path, ("path", view.Path));

    /// <summary>Whether the daemon reported a path, so the view can hide the line when it did not.</summary>
    public bool HasPath => PathText.Length > 0;

    /// <summary>The account the operation belongs to; empty when the daemon named none.</summary>
    public string AccountText { get; } = string.IsNullOrEmpty(view.AccountName) ? string.Empty : localisation.Format(QueueText.DeadLetters_Account, ("account", view.AccountName));

    /// <summary>Whether the daemon named an account, so the view can hide the text when it did not.</summary>
    public bool HasAccount => AccountText.Length > 0;

    /// <summary>How many times the daemon tried before giving up.</summary>
    public string AttemptsText { get; } = localisation.Format(QueueText.DeadLetters_Attempts, ("count", view.Attempts));

    /// <summary>The daemon's identity for the item acted on.</summary>
    public Guid ItemId => view.ItemId;

    /// <summary>The path as reported, without a label; empty when the daemon does not know the item.</summary>
    public string FullPath => view.Path;

    /// <summary>The account name as reported, without a label; empty when the daemon named none.</summary>
    public string AccountName => view.AccountName;

    /// <summary>The number of attempts, without a label.</summary>
    public string Attempts { get; } = culture.FormatNumber(view.Attempts);

    /// <summary>Whether the recorded text is a provider error, so <see cref="Message"/>, <see cref="Code"/> and <see cref="RecordedLink"/> have values.</summary>
    public bool IsRecordedError => recorded.Success;

    /// <summary>The message of a recorded provider error, with a Graph 409 explained as a refused write rather than a sync conflict; otherwise empty.</summary>
    public string Message => IsGraphWriteRefused ? localisation.Get(QueueText.DeadLetters_GraphWriteRefused) : recorded.Groups["message"].Value;

    /// <summary>The error code of a recorded provider error; otherwise empty.</summary>
    public string Code => recorded.Groups["code"].Value;

    /// <summary>The help link of a recorded provider error as plain text, whether or not it may be opened; otherwise empty.</summary>
    public string RecordedLink => recorded.Groups["link"].Value;

    /// <summary>The whole error text as the daemon recorded it, or a note that no reason was recorded.</summary>
    public string RecordedText => view.LastError ?? localisation.Get(QueueText.DeadLetters_NoError);

    /// <summary>Why the last attempt failed: the message and error code of a recorded provider error, followed by its link when that cannot be opened; any other text unchanged; or a note that no reason was recorded.</summary>
    public string ErrorText => !recorded.Success
        ? view.LastError ?? localisation.Get(QueueText.DeadLetters_NoError)
        : localisation.Format(QueueText.DeadLetters_Error, ("message", Message), ("code", recorded.Groups["code"].Value)) + (HasLink ? string.Empty : $" {recorded.Groups["link"].Value}");

    // GraphErrors records Graph's 409 (concurrent writes to one path) as "Graph returned 409 ..."; it is not a sync conflict, so it gets plain words.
    private bool IsGraphWriteRefused => recorded.Groups["message"].Value.StartsWith("Graph returned 409 ", StringComparison.Ordinal);

    /// <summary>The help page of the recorded error; empty unless it is an <c>https</c> address.</summary>
    public string LinkText => HelpPage?.AbsoluteUri ?? string.Empty;

    /// <summary>Whether there is a help page to open.</summary>
    public bool HasLink => HelpPage is not null;

    // The stored error is untrusted text: nothing but an absolute https address may reach the browser.
    private Uri? HelpPage => Uri.TryCreate(recorded.Groups["link"].Value, UriKind.Absolute, out var page) && page.Scheme == Uri.UriSchemeHttps ? page : null;

    /// <summary>Opens <see cref="LinkText"/> in the browser. Does nothing when there is no help page.</summary>
    public IAsyncRelayCommand OpenLinkCommand => openLink ??= new AsyncRelayCommand(cancellationToken => HelpPage is { } page ? queue.OpenLinkAsync(page, cancellationToken) : Task.CompletedTask);

    /// <summary>The day the operation was queued, in the culture's format.</summary>
    public string DateText { get; } = culture.FormatDate(view.CreatedUtc);

    /// <summary>The time the operation was queued, in the culture's format.</summary>
    public string TimeText { get; } = culture.FormatTime(view.CreatedUtc);

    /// <summary>Asks the daemon to try the operation again.</summary>
    public IAsyncRelayCommand RetryCommand { get; } = new AsyncRelayCommand(cancellationToken => queue.RetryAsync(view.OperationId, cancellationToken));

    /// <summary>Asks the daemon to drop the operation.</summary>
    public IAsyncRelayCommand IgnoreCommand { get; } = new AsyncRelayCommand(cancellationToken => queue.IgnoreAsync(view.OperationId, cancellationToken));

    /// <summary>Shows this operation in the details panel. Sends nothing to the daemon.</summary>
    public IRelayCommand DetailsCommand { get; } = new RelayCommand(() => queue.ShowDetails(view));

    // The text the daemon stores for a dead-lettered ProviderError (its record ToString). RateLimited is always retried, so never ends up here.
    [GeneratedRegex(@"^(?:Transient|AuthenticationFailed|Permanent|InvalidDeltaToken) \{ Message = (?<message>.*), Code = (?<code>CS-[A-Z]{2,12}-[0-9]{4}), HelpLink = (?<link>\S+) \}\z", RegexOptions.Singleline | RegexOptions.NonBacktracking)]
    private static partial Regex RecordedError();
}
