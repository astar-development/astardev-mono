namespace AStarDev.CloudSync.Ports;

/// <summary>How many files one category holds.</summary>
/// <param name="Name">The category's name.</param>
/// <param name="FileCount">How many files have at least one active term in it.</param>
public sealed record CategoryCount(string Name, long FileCount);
