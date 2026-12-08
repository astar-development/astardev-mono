using AStarDev.CloudSync.Presentation.Navigation;

namespace AStarDev.CloudSync.UI.TestsUnit.Navigation;

internal sealed class FakeScreen(ScreenId id) : IScreen
{
    public string? LastTargetId { get; private set; }

    public ScreenId Id => id;

    public string Title => id.ToString();

    public string Glyph => string.Empty;

    public List<bool> Shown { get; } = [];

    public void OnNavigatedTo(string? targetId) => LastTargetId = targetId;

    public void OnShownChanged(bool shown) => Shown.Add(shown);
}
