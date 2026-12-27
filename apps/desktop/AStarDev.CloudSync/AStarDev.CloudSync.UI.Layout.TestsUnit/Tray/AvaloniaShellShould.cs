using AStarDev.CloudSync.UI.Tray;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.CloudSync.UI.Layout.TestsUnit.Tray;

public sealed class AvaloniaShellShould : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("shell").FullName;

    public void Dispose() => Directory.Delete(folder, true);

    [Fact]
    public Task open_the_window_where_it_was_when_it_last_hid()
        => HeadlessUi.Run(async () =>
        {
            var path = Path.Combine(folder, "window-placement.json");
            var first = Shown(path);
            first.Window!.Position = new(120, 90);
            (first.Window.Width, first.Window.Height) = (900, 600);
            await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            first.Hide();

            var second = Shown(path);

            (second.Window!.Position, second.Window.ClientSize).ShouldBe((new PixelPoint(120, 90), new Size(900, 600)));
            first.Window.Close();
            second.Window.Close();
        });

    private static AvaloniaShell Shown(string path)
    {
        var shell = new AvaloniaShell(path, NullLogger<AvaloniaShell>.Instance);
        shell.Attach(new Window(), new ClassicDesktopStyleApplicationLifetime());
        shell.Show();

        return shell;
    }
}
