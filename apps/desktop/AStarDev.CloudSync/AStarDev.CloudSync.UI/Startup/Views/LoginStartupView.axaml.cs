using Avalonia.Controls;

namespace AStarDev.CloudSync.UI.Startup.Views;

/// <summary>The start at login switch with its note and message. Its data context is a <c>LoginStartupViewModel</c>; Settings and onboarding both show it.</summary>
public partial class LoginStartupView : UserControl
{
    /// <summary>Builds the controls declared in <c>LoginStartupView.axaml</c>.</summary>
    public LoginStartupView() => InitializeComponent();
}
