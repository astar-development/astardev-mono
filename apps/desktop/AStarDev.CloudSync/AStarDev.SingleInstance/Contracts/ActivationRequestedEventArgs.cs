namespace AStarDev.SingleInstance;

/// <summary>A second launch's request to the running instance.</summary>
/// <param name="target">What it asked to show, from <see cref="SingleInstanceOptions.ShowTarget"/>; null just shows the window.</param>
public sealed class ActivationRequestedEventArgs(string? target) : EventArgs
{
    /// <summary>What the second launch asked to show; null just shows the window.</summary>
    public string? Target { get; } = target;
}
