namespace AStarDev.WallhavenScraper.Application;

/// <summary>The pages the main window's navigation rail switches between.</summary>
internal enum NavigationPage
{
    /// <summary>Run and Cancel, the mode pills, the status and the latest thumbnail.</summary>
    Run,

    /// <summary>The search categories: include, add and remove.</summary>
    Categories,

    /// <summary>The tag flag editor.</summary>
    Tags,

    /// <summary>Site, folders, person categories, famous people, Save, Import and Export.</summary>
    Settings
}
