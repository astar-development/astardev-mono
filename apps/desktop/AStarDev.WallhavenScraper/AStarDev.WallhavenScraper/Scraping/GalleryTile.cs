using Avalonia.Media;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>A wallpaper saved this run, as shown in the Run page's gallery.</summary>
/// <param name="Image">The decoded thumbnail; the gallery disposes it when the tile is dropped.</param>
/// <param name="Name">The saved file's name, for the tile's tooltip and accessible name.</param>
/// <param name="Order">The save's position in the run, so a decode that finishes late still lands in save order.</param>
internal sealed record GalleryTile(IImage Image, string Name, long Order);
