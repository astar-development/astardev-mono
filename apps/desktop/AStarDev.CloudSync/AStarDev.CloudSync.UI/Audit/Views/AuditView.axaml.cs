using Avalonia.Controls;
using AStarDev.CloudSync.UI.Notifications;
using AStarDev.CloudSync.UI.Presentation;

namespace AStarDev.CloudSync.UI.Audit.Views;

/// <summary>Shows the Audit screen: the recorded entries. <c>ViewLocator</c> creates it for <c>AuditViewModel</c>.</summary>
public partial class AuditView : UserControl
{
    /// <summary>Builds the controls declared in <c>AuditView.axaml</c>.</summary>
    public AuditView()
    {
        InitializeComponent();
    }
}
