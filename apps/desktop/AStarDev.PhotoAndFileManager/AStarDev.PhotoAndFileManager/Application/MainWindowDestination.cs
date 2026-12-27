namespace AStarDev.PhotoAndFileManager.Application;

/// <summary>A group of related photo and file manager screens.</summary>
internal enum MainWindowArea
{
    Home,
    Browse,
    Organise,
    Review,
    Personalise,
    System
}

/// <summary>A destination shown in the main window's navigation rail.</summary>
/// <param name="Area">The group of screens.</param>
/// <param name="Glyph">The rail icon.</param>
/// <param name="Title">The accessible and tooltip title.</param>
internal sealed record MainWindowDestination(MainWindowArea Area, string Glyph, string Title);
