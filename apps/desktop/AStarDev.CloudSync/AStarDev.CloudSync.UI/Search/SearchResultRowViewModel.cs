using AStarDev.CloudSync.UI.Presentation;
using Avalonia.Media;

namespace AStarDev.CloudSync.UI.Search;

/// <summary>One found file, as text, with its thumbnail when one has been read. The path comes from the user's files, so <see cref="ToString"/> is redacted.</summary>
internal sealed class SearchResultRowViewModel : ViewModelBase
{
    private IImage? thumbnail;

    /// <summary>The file name.</summary>
    public required string Name { get; init; }

    /// <summary>Where the file sits below the sync root.</summary>
    public required string Path { get; init; }

    /// <summary>The size, formatted.</summary>
    public required string SizeText { get; init; }

    /// <summary>The file's categories, comma separated; empty when it has none.</summary>
    public required string CategoriesText { get; init; }

    /// <summary>The name of the account that holds the file.</summary>
    public required string AccountName { get; init; }

    /// <summary>What the tile says while there is no thumbnail: the file's first term, or a word for any file.</summary>
    public required string TileText { get; init; }

    /// <summary>The image file to draw a thumbnail from; <see langword="null"/> when the file is not a local image.</summary>
    public required string? ImagePath { get; init; }

    /// <summary>The thumbnail; <see langword="null"/> while the tile shows <see cref="TileText"/>.</summary>
    public IImage? Thumbnail
    {
        get => thumbnail;
        set
        {
            var old = thumbnail;
            if (!SetProperty(ref thumbnail, value)) return;

            OnPropertyChanged(nameof(HasThumbnail));
            OnPropertyChanged(nameof(HasNoThumbnail));
            (old as IDisposable)?.Dispose();
        }
    }

    /// <summary>True when there is a thumbnail to draw.</summary>
    public bool HasThumbnail => thumbnail is not null;

    /// <summary>True when the tile shows its text.</summary>
    public bool HasNoThumbnail => thumbnail is null;

    /// <summary>Returns a redacted form, because the path comes from the user's files.</summary>
    public override string ToString() => "SearchResultRowViewModel(redacted)";
}
