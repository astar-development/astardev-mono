using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Presentation.Queue;

/// <summary>One entry of the "Resolve all" dropdown.</summary>
/// <param name="Value">The resolution sent to the daemon.</param>
/// <param name="Text">Its name in the current language.</param>
internal sealed record ResolutionChoice(DeadLetterResolution Value, string Text);
