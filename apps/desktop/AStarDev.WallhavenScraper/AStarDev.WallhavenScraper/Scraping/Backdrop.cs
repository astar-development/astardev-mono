using Avalonia.Media;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>The latest save as the window's background: a small copy, blurred when shown, and the accent colour taken from it.</summary>
/// <param name="Image">The small decoded copy; whoever drops it disposes it.</param>
/// <param name="Accent">The accent colour; <see langword="null"/> when the image is too grey to have a hue.</param>
internal sealed record Backdrop(IImage Image, Color? Accent);
