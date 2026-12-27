using AStarDev.Desktop.Notifications;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Memories;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Memories;

/// <summary>Records the notifications it is asked to show and shows none of them, so no test ever pops up on this desktop.</summary>
internal sealed class FakeDesktopNotifier : IDesktopNotifier
{
    public List<(DesktopNotification Notification, TimeSpan ClickTimeout)> Shown { get; } = [];

    public bool Click { get; set; }

    public string? FailWith { get; set; }

    public Task<Result<bool, string>> ShowAsync(DesktopNotification notification, TimeSpan clickTimeout, CancellationToken cancellationToken)
    {
        Shown.Add((notification, clickTimeout));

        return Task.FromResult(FailWith is null ? Result.Success<bool, string>(Click) : Result.Failure<bool, string>(FailWith));
    }
}
