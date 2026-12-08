using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.Search;

/// <summary>The size of one screen's thumbnail tiles, chosen with a slider. The daemon remembers it under the screen's own setting; a new size is saved once the slider has rested, so dragging sends one request.</summary>
internal sealed class ThumbnailSizeViewModel : ViewModelBase
{
    /// <summary>The smallest size in pixels.</summary>
    public const int Minimum = 48;

    /// <summary>The largest size in pixels.</summary>
    public const int Maximum = 256;

    /// <summary>The step between sizes in pixels.</summary>
    public const int Step = 16;

    /// <summary>The size used when none, or an invalid one, is stored.</summary>
    public const int Default = 64;

    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);

    private readonly string settingKey;
    private readonly Func<IIpcClient> createClient;
    private readonly TimeProvider time;
    private readonly ILocalisationService localisation;
    private readonly Action<string> showError;
    private CancellationTokenSource pending = new();
    private int value = Default;

    /// <summary>Creates the size at <see cref="Default"/> until <see cref="Apply"/> reads the stored one.</summary>
    /// <param name="settingKey">The setting the daemon keeps the size under.</param>
    /// <param name="createClient">Creates a fresh client per request; one client is one connection.</param>
    /// <param name="time">Times the wait before a new size is saved.</param>
    /// <param name="localisation">Words a refused save.</param>
    /// <param name="showError">Shows why a save failed.</param>
    public ThumbnailSizeViewModel(string settingKey, Func<IIpcClient> createClient, TimeProvider time, ILocalisationService localisation, Action<string> showError)
    {
        this.settingKey = settingKey;
        this.createClient = createClient;
        this.time = time;
        this.localisation = localisation;
        this.showError = showError;
    }

    /// <summary>The width and height of each tile in pixels. Changing it is saved by the daemon once it rests.</summary>
    public int Value
    {
        get => value;
        set
        {
            if (!SetProperty(ref this.value, value)) return;

            pending.Cancel();
            pending.Dispose();
            pending = new CancellationTokenSource();
            Saved = SaveLaterAsync(value, pending.Token);
        }
    }

    /// <summary>Completes when the last change has been saved, or replaced by a newer one.</summary>
    public Task Saved { get; private set; } = Task.CompletedTask;

    /// <summary>Shows the size stored in <paramref name="settings"/>, or <see cref="Default"/> when it is missing or not one the slider offers. Nothing is saved.</summary>
    /// <param name="settings">Every setting the daemon keeps.</param>
    public void Apply(IReadOnlyDictionary<string, string> settings)
        => SetProperty(ref value, Parse(settings.GetValueOrDefault(settingKey)), nameof(Value));

    private static int Parse(string? stored)
        => int.TryParse(stored, NumberStyles.None, CultureInfo.InvariantCulture, out var size) && size is >= Minimum and <= Maximum && (size - Minimum) % Step == 0 ? size : Default;

    private async Task SaveLaterAsync(int size, CancellationToken cancellationToken)
    {
        await Task.Delay(SaveDelay, time, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (cancellationToken.IsCancellationRequested) return;

        await using var client = createClient();
        var saved = await client.ConnectAsync(CancellationToken.None).MapErrorAsync(ConnectFailure.From)
            .BindAsync(async Task<Result<CommandResult, ConnectFailure>> (_) => await client.SendAsync(new SetSetting(settingKey, size.ToString(CultureInfo.InvariantCulture)), CancellationToken.None).MapErrorAsync(ConnectFailure.From));
        switch (saved)
        {
            case Ok<CommandResult, ConnectFailure> ok when ok.Value.Outcome != CommandOutcome.Accepted:
                showError(ok.Value.Message ?? localisation.Get(SearchText.Thumbnails_NotSaved));
                break;
            case Fail<CommandResult, ConnectFailure> fail:
                showError(fail.Error.Message);
                break;
        }
    }
}
