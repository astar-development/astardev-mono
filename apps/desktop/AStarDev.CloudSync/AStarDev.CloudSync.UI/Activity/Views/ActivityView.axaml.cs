using Avalonia.Controls;
using AStarDev.CloudSync.UI.Notifications;
using AStarDev.CloudSync.UI.Presentation;

namespace AStarDev.CloudSync.UI.Activity.Views;

/// <summary>Shows the Activity screen: its title and the shared operation list. <c>ViewLocator</c> creates it for <c>ActivityViewModel</c>.</summary>
public partial class ActivityView : UserControl
{
    /// <summary>Builds the controls declared in <c>ActivityView.axaml</c>.</summary>
    public ActivityView()
    {
        InitializeComponent();
    }
}
