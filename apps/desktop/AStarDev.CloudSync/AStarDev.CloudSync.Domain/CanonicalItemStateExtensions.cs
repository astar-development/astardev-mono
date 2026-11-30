namespace AStarDev.CloudSync.Domain;

public static class CanonicalItemStateExtensions
{
    extension(CanonicalItemState state)
    {
        public string PathOrEmpty => state.Remote?.Path.Value ?? state.Local?.Path.Value ?? state.Known?.Path.Value ?? string.Empty;
    }
}
