using System.IO.Abstractions;

namespace AStarDev.SingleInstance;

/// <summary>Where the lock and hand-off socket live and how long a second launch waits for an answer.</summary>
public sealed record SingleInstanceOptions
{
    internal SingleInstanceOptions(IDirectoryInfo dataFolder, string name, TimeSpan handOffTimeout)
    {
        DataFolder = dataFolder;
        Name = name;
        HandOffTimeout = handOffTimeout;
    }

    /// <summary>The per-user folder that holds <c>{Name}.lock</c> and <c>{Name}.sock</c>.</summary>
    public IDirectoryInfo DataFolder { get; }

    /// <summary>The file name stem for the lock and the socket.</summary>
    public string Name { get; }

    /// <summary>How long a second launch waits for the running instance to answer.</summary>
    public TimeSpan HandOffTimeout { get; }

    /// <summary>
    /// What a second launch asks the running instance to show, such as <c>memories</c>, passed to <see cref="PrimaryInstance.ActivationRequested"/>; none just shows the window.
    /// One word of at most 16 ASCII letters, digits or hyphens.
    /// </summary>
    /// <exception cref="ArgumentException">The value is not one such word.</exception>
    public string? ShowTarget
    {
        get;
        init => field = value is null || (value.Length is > 0 and <= MaxShowTargetLength && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            ? value
            : throw new ArgumentException($"A show target is one word of at most {MaxShowTargetLength} ASCII letters, digits or hyphens.", nameof(value));
    }

    private const int MaxShowTargetLength = 16;

    /// <summary>Returns a redacted form, so the folder path never reaches logs by accident.</summary>
    public override string ToString() => "SingleInstanceOptions(redacted)";
}
