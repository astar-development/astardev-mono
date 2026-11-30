using CommunityToolkit.Mvvm.ComponentModel;
using AStarDev.CloudSync.UI.Notifications;

namespace AStarDev.CloudSync.UI.Diagnostics;

/// <summary>One account's "folder scanned" switch in the Notifications settings. Flipping it changes the shared mute list at once; nothing reaches the daemon until the settings are saved.</summary>
/// <param name="id">The account the switch is for.</param>
/// <param name="name">The account's name as shown to the user.</param>
/// <param name="muted">The settings' mute list, shared by every row.</param>
internal sealed class FolderScannedAccountViewModel(Guid id, string name, ISet<Guid> muted) : ObservableObject
{
    /// <summary>The account's name as shown to the user.</summary>
    public string Name => name;

    /// <summary>Whether a finished folder of this account raises a notification; on unless the account is in the mute list.</summary>
    public bool IsEnabled
    {
        get => !muted.Contains(id);
        set
        {
            if (value) muted.Remove(id);
            else muted.Add(id);
            OnPropertyChanged();
        }
    }
}
