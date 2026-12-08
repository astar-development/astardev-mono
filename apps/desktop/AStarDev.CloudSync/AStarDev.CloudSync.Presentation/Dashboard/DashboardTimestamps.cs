using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.Dashboard;

/// <summary>Recent dashboard activity times.</summary>
/// <param name="LastReconciliation">When the last reconciliation succeeded; none before the first.</param>
/// <param name="LastProviderPoll">When a provider was last polled.</param>
/// <param name="LastQueueActivity">When an operation last completed.</param>
internal sealed record DashboardTimestamps(Option<DateTimeOffset> LastReconciliation, Option<DateTimeOffset> LastProviderPoll, Option<DateTimeOffset> LastQueueActivity);
