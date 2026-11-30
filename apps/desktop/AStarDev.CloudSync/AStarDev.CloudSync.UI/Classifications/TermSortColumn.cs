using AStarDev.CloudSync.UI.Notifications;

namespace AStarDev.CloudSync.UI.Classifications;

/// <summary>What the terms list is ordered by.</summary>
internal enum TermSortColumn
{
    /// <summary>The term text.</summary>
    Text,

    /// <summary>The category name.</summary>
    Category,

    /// <summary>The number of files linked to the term.</summary>
    Files
}
