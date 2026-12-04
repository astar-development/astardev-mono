namespace AStarDev.CloudSync.IPC;

/// <summary>What identifies a request in its metrics.</summary>
/// <param name="Side">Whether the client or the server recorded it.</param>
/// <param name="Kind">The envelope kind.</param>
/// <param name="Type">The message type name.</param>
internal readonly record struct RequestTags(string Side, string Kind, string Type);
