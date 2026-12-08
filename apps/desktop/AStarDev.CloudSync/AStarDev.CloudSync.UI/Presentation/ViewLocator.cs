using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using AStarDev.CloudSync.Presentation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace AStarDev.CloudSync.UI.Presentation;

/// <summary>
/// Given a view model, returns the corresponding view if possible.
/// </summary>
[RequiresUnreferencedCode(
    "Default implementation of ViewLocator involves reflection which may be trimmed away.",
    Url = "https://docs.avaloniaui.net/docs/concepts/view-locator")]
public partial class ViewLocator : IDataTemplate
{
    /// <summary>
    /// Creates the view for <paramref name="param"/> by convention: its full type name with <c>ViewModel</c> replaced by <c>View</c>.
    /// A view model shared from <c>AStarDev.CloudSync.Presentation</c> finds its view under the same path in <c>AStarDev.CloudSync.UI</c>.
    /// </summary>
    /// <returns>A new view; a <see cref="TextBlock"/> naming the missing type when no view matches; <see langword="null"/> for a <see langword="null"/> data context.</returns>
    public Control? Build(object? param)
    {
        if (param is null)
            return null;

        var name = SharedPrefix().Replace(param.GetType().FullName!, UiPrefix).Replace("ViewModel", "View", StringComparison.Ordinal);
        var type = Type.GetType(name);
        if (type is null)
        {
            var namespaceEnd = name.LastIndexOf('.');
            if (namespaceEnd >= 0)
                type = Type.GetType($"{name[..namespaceEnd]}.Views.{name[(namespaceEnd + 1)..]}");
        }

        if (type != null)
        {
            return (Control)Activator.CreateInstance(type)!;
        }

        return new TextBlock { Text = "Not Found: " + name };
    }

    private const string UiPrefix = "AStarDev.CloudSync.UI.";

    [GeneratedRegex(@"^AStarDev\.CloudSync\.Presentation\.")]
    private static partial Regex SharedPrefix();

    /// <summary>Claims only <see cref="ViewModelBase"/> instances, so any other data context falls through to other templates.</summary>
    public bool Match(object? data) => data is ViewModelBase;
}
