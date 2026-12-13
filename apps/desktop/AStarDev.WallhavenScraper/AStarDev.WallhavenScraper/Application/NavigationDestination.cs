namespace AStarDev.WallhavenScraper.Application;

/// <summary>One entry on the main window's navigation rail.</summary>
/// <param name="Page">The page the entry shows.</param>
/// <param name="Glyph">The emoji drawn on the rail.</param>
/// <param name="Title">The localised page name, for the tooltip and accessible name.</param>
internal sealed record NavigationDestination(NavigationPage Page, string Glyph, string Title);
