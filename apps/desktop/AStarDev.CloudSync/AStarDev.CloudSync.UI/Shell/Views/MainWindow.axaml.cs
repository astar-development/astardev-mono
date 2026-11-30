using Avalonia.Controls;
using AStarDev.CloudSync.UI.Notifications;
using AStarDev.CloudSync.UI.Application;

namespace AStarDev.CloudSync.UI.Shell.Views;

/// <summary>Top-level desktop window. Layout lives in <c>MainWindow.axaml</c>; <see cref="App"/> sets its data context.</summary>
public partial class MainWindow : Window
{
    /// <summary>Builds the controls declared in <c>MainWindow.axaml</c>. Parameterless so the Avalonia designer can create it.</summary>
    public MainWindow()
    {
        InitializeComponent();
    }
}