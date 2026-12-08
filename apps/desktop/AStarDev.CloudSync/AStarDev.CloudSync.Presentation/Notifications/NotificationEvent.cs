using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.Notifications;

/// <summary>One thing that happened.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="SubjectId">The provider, conflict or activity record it concerns. Events of the same kind and subject aggregate; it is also the deep link target id.</param>
/// <param name="Message">Words that replace the kind's general message, such as one naming the account and folder; none keeps the general message.</param>
internal sealed record NotificationEvent(NotificationEventKind Kind, string SubjectId, Option<string> Message)
{
    /// <summary>An event shown with its kind's general message.</summary>
    /// <param name="kind">What happened.</param>
    /// <param name="subjectId">The record it concerns, as for the primary constructor.</param>
    public NotificationEvent(NotificationEventKind kind, string subjectId)
        : this(kind, subjectId, Option.None<string>())
    {
    }
}
