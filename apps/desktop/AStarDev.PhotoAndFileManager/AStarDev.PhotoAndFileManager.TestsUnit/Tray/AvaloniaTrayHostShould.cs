using AStarDev.PhotoAndFileManager.Tray;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Tray;

public sealed class AvaloniaTrayHostShould : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("trayhost").FullName;

    public void Dispose() => Directory.Delete(folder, true);

    [Fact]
    public Task open_the_window_where_it_was_when_it_last_hid()
        => HeadlessUi.Run(async () =>
        {
            var path = Path.Combine(folder, "window-placement.json");
            var (first, firstHost) = Shown(path);
            first.Position = new(120, 90);
            (first.Width, first.Height) = (900, 600);
            await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            firstHost.Hide();

            var (second, _) = Shown(path);

            (second.Position, second.ClientSize).ShouldBe((new PixelPoint(120, 90), new Size(900, 600)));
            first.Close();
            second.Close();
        });

    private static (Window Window, AvaloniaTrayHost Host) Shown(string path)
    {
        var window = new Window();
        var host = new AvaloniaTrayHost(window, new ClassicDesktopStyleApplicationLifetime(), path, NullLogger<AvaloniaTrayHost>.Instance);
        host.Show();

        return (window, host);
    }
}
