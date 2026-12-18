using AStarDev.CloudSync.Presentation;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.UI.Startup;

/// <summary>
/// The start at login switch, shown in Settings' General category and on the onboarding review step. Off until CloudSync's unit and autostart entry are both found on disk.
/// Flipping it applies the change at once; a refusal or failure lands in <see cref="Message"/> and the switch goes back to what is on disk.
/// </summary>
/// <param name="installer">Writes, enables and removes the files.</param>
/// <param name="localisation">Words the messages.</param>
internal sealed partial class LoginStartupViewModel(LoginStartupInstaller installer, ILocalisationService localisation) : ViewModelBase
{
    private readonly SemaphoreSlim changing = new(1, 1);
    private bool isOn = installer.IsOn;

    /// <summary>Whether CloudSync starts at login. Setting it runs <c>ChangeCommand</c>.</summary>
    public bool IsOn
    {
        get => isOn;
        set
        {
            if (value != isOn) ChangeCommand.Execute(value);
        }
    }

    /// <summary>Why the last change did not happen, such as the daemon not being published; <see langword="null"/> after one that worked.</summary>
    [ObservableProperty]
    public partial string? Message { get; set; }

    /// <summary>Turns starting at login on or off, one change at a time, then shows what is on disk. Exposed to the view as <c>ChangeCommand</c>.</summary>
    /// <param name="on">Whether to turn it on.</param>
    /// <param name="cancellationToken">Cancelling abandons the change part way.</param>
    public async Task ChangeAsync(bool on, CancellationToken cancellationToken)
    {
        await changing.WaitAsync(cancellationToken);

        try
        {
            _ = SetProperty(ref isOn, on, nameof(IsOn));
            Message = (on ? await TurnOnAsync(cancellationToken) : Failed(await installer.TurnOffAsync(cancellationToken))).ToNullable();
            _ = SetProperty(ref isOn, installer.IsOn, nameof(IsOn));
        }
        finally
        {
            changing.Release();
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task Change(bool on) => ChangeAsync(on, CancellationToken.None);

    private async Task<Option<string>> TurnOnAsync(CancellationToken cancellationToken)
    {
        if (!installer.IsDaemonPublished) return Option.Some(localisation.Format(SettingsText.StartAtLogin_NotPublished, ("folder", installer.DaemonFolder)));
        if (installer.Blocker is Option<string>.Some blocker) return Option.Some(localisation.Format(SettingsText.StartAtLogin_NotOurs, ("path", blocker.Value)));

        return Failed(await installer.TurnOnAsync(cancellationToken));
    }

    private Option<string> Failed(Result<Unit, string> result)
        => result.Match(_ => Option.None<string>(), reason => Option.Some(localisation.Format(SettingsText.StartAtLogin_Failed, ("reason", reason))));
}
