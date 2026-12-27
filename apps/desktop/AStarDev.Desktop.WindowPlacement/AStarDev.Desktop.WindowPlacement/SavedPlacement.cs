using System.Text.Json.Serialization;

namespace AStarDev.Desktop.WindowPlacement;

/// <summary>What is kept about a window between runs.</summary>
/// <param name="Monitor">The connector name of the monitor the window was on, such as <c>DP-1</c>; <see langword="null"/> when the platform gives none.</param>
/// <param name="X">The frame's left edge in its normal state, in physical pixels from the monitor's left edge.</param>
/// <param name="Y">The frame's top edge in its normal state, in physical pixels from the monitor's top edge.</param>
/// <param name="Width">The content's width in its normal state, in logical pixels.</param>
/// <param name="Height">The content's height in its normal state, in logical pixels.</param>
/// <param name="IsMaximised">Whether the window was maximised, or minimised from maximised.</param>
internal sealed record SavedPlacement(string? Monitor, int X, int Y, double Width, double Height, bool IsMaximised)
{
    // X11 coordinates and window sizes are 16-bit.
    private const int Limit = short.MaxValue;

    /// <summary>Whether every value is one a real window could have.</summary>
    [JsonIgnore]
    public bool IsPlausible => X is > -Limit and < Limit && Y is > -Limit and < Limit && Width is >= 1 and < Limit && Height is >= 1 and < Limit;
}
