using AStarDev.CloudSync.UI.Search;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AStarDev.CloudSync.UI.Search.Views;

/// <summary>Loads one row's image on the UI side, with the same online-only safeguard as Avalonia Search.</summary>
public partial class SearchThumbnailView : UserControl
{
    private static readonly IThumbnailLoader Loader = new ThumbnailLoader();
    private static readonly SemaphoreSlim DecodeGate = new(1, 1);

    /// <summary>Identifies the local image path property.</summary>
    public static readonly StyledProperty<string?> ImagePathProperty = AvaloniaProperty.Register<SearchThumbnailView, string?>(nameof(ImagePath));

    /// <summary>Identifies the fallback text property.</summary>
    public static readonly StyledProperty<string> FallbackTextProperty = AvaloniaProperty.Register<SearchThumbnailView, string>(nameof(FallbackText), string.Empty);

    /// <summary>Identifies the image's accessible name property.</summary>
    public static readonly StyledProperty<string> ImageNameProperty = AvaloniaProperty.Register<SearchThumbnailView, string>(nameof(ImageName), string.Empty);

    /// <summary>Identifies whether the image tile is enabled.</summary>
    public static readonly StyledProperty<bool> ShowThumbnailProperty = AvaloniaProperty.Register<SearchThumbnailView, bool>(nameof(ShowThumbnail), true);

    private CancellationTokenSource? loadCancellation;
    private IImage? thumbnail;

    /// <summary>Builds the image and fallback text declared in <c>SearchThumbnailView.axaml</c>.</summary>
    public SearchThumbnailView()
    {
        InitializeComponent();
        UpdateVisual();
    }

    /// <summary>The absolute local path for the image, or <see langword="null"/> when there is none.</summary>
    public string? ImagePath
    {
        get => GetValue(ImagePathProperty);
        set => SetValue(ImagePathProperty, value);
    }

    /// <summary>The text shown when no image can be read.</summary>
    public string FallbackText
    {
        get => GetValue(FallbackTextProperty);
        set => SetValue(FallbackTextProperty, value);
    }

    /// <summary>The accessible name for the image.</summary>
    public string ImageName
    {
        get => GetValue(ImageNameProperty);
        set => SetValue(ImageNameProperty, value);
    }

    /// <summary>Whether this tile should load and show its image.</summary>
    public bool ShowThumbnail
    {
        get => GetValue(ShowThumbnailProperty);
        set => SetValue(ShowThumbnailProperty, value);
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ShowThumbnailProperty)
        {
            if (ShowThumbnail && VisualRoot is not null) _ = LoadThumbnailAsync();
            else
            {
                CancelLoad();
                SetThumbnail(null);
            }
        }
        if (change.Property == ImagePathProperty && ShowThumbnail && VisualRoot is not null) _ = LoadThumbnailAsync();
        if (change.Property == FallbackTextProperty || change.Property == ImageNameProperty) UpdateVisual();
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (ShowThumbnail) _ = LoadThumbnailAsync();
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        CancelLoad();
        SetThumbnail(null);
        base.OnDetachedFromVisualTree(e);
    }

    private async Task LoadThumbnailAsync()
    {
        CancelLoad();
        if (!ShowThumbnail || ImagePath is not { } path)
        {
            SetThumbnail(null);

            return;
        }

        var source = new CancellationTokenSource();
        loadCancellation = source;
        IImage? image = null;
        var acquired = false;
        var cancelled = false;
        try
        {
            await DecodeGate.WaitAsync(source.Token);
            acquired = true;
            image = await Loader.LoadAsync(path, source.Token);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            return;
        }
        finally
        {
            if (acquired) DecodeGate.Release();
            cancelled = source.IsCancellationRequested;
            if (ReferenceEquals(loadCancellation, source)) loadCancellation = null;
            source.Dispose();
        }

        if (cancelled || !string.Equals(path, ImagePath, StringComparison.Ordinal))
        {
            (image as IDisposable)?.Dispose();

            return;
        }

        SetThumbnail(image);
    }

    private void CancelLoad()
    {
        loadCancellation?.Cancel();
        loadCancellation = null;
    }

    private void SetThumbnail(IImage? value)
    {
        var old = thumbnail;
        thumbnail = value;
        UpdateVisual();
        if (!ReferenceEquals(old, value)) (old as IDisposable)?.Dispose();
    }

    private void UpdateVisual()
    {
        if (Fallback is null || ThumbnailImage is null) return;

        Fallback.Text = FallbackText;
        Fallback.IsVisible = thumbnail is null;
        ThumbnailImage.Source = thumbnail;
        ThumbnailImage.IsVisible = thumbnail is not null;
        AutomationProperties.SetName(ThumbnailImage, ImageName);
    }
}
