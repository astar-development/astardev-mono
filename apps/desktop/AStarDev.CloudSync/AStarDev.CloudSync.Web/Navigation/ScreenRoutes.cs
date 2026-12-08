using System.Text.RegularExpressions;
using AStarDev.CloudSync.Presentation.Navigation;

namespace AStarDev.CloudSync.Web.Navigation;

/// <summary>The one map between a <see cref="ScreenId"/> and its web address: <c>/{id in kebab case}</c>, with a deep-link target as the <c>target</c> query value.</summary>
internal static partial class ScreenRoutes
{
    /// <summary>The query name that carries the deep-link target.</summary>
    public const string TargetQueryName = "target";

    /// <summary>The address of <paramref name="screen"/>, relative to the site root.</summary>
    /// <param name="screen">The destination.</param>
    /// <param name="targetId">An item to focus on the screen; blank counts as none.</param>
    public static string RouteOf(ScreenId screen, string? targetId = null)
    {
        var path = $"/{Kebab().Replace(screen.ToString(), "$1-$2").ToLowerInvariant()}";

        return string.IsNullOrWhiteSpace(targetId) ? path : $"{path}?{TargetQueryName}={Uri.EscapeDataString(targetId)}";
    }

    /// <summary>The screen whose address <paramref name="relativePath"/> is, ignoring case, a trailing slash and any query.</summary>
    /// <param name="relativePath">A path relative to the site root, such as <c>NavigationManager.ToBaseRelativePath</c> gives.</param>
    /// <returns>The screen, or <see langword="null"/> when the path is no screen's.</returns>
    public static ScreenId? ScreenOf(string relativePath)
    {
        var path = relativePath.Split('?', '#')[0].Trim('/');

        return Enum.GetValues<ScreenId>().Select(screen => (ScreenId?)screen).FirstOrDefault(screen => string.Equals(RouteOf(screen!.Value)[1..], path, StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex Kebab();
}
