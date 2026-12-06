using System.Text.RegularExpressions;
using AStarDev.CloudSync.Ports;

namespace AStarDev.CloudSync.Persistence;

/// <summary>The default and the accepted values of every setting in <see cref="SettingNames"/>.</summary>
internal static partial class SettingDefinitions
{
    private static readonly string[] themes = ["Dark", "Light", "Hacker", "Purple Unicorn", "System"];

    private static readonly string[] booleans = ["true", "false"];

    private static readonly Dictionary<string, (string Default, Func<string, bool> IsValid)> all = new()
    {
        [SettingNames.Theme] = ("Dark", themes.Contains),
        [SettingNames.Language] = ("en-GB", IsLanguageTag),
        [SettingNames.NotifyOnConflict] = ("true", booleans.Contains),
        [SettingNames.NotifyOnError] = ("true", booleans.Contains),
        [SettingNames.NotifyOnCompletion] = ("false", booleans.Contains),
        [SettingNames.FolderScannedMutedAccounts] = ("", IsAccountIdList),
        [SettingNames.AuditRetentionDays] = ("90", IsPositiveWholeNumber),
        [SettingNames.TelemetryRetentionDays] = ("7", IsPositiveWholeNumber),
        [SettingNames.OperationRetentionDays] = ("30", IsPositiveWholeNumber),
        [SettingNames.ExtraParallelOperations] = ("4", IsExtraParallelOperations),
        [SettingNames.SearchThumbnails] = ("true", booleans.Contains),
        [SettingNames.SearchThumbnailSize] = ("64", IsThumbnailSize),
        [SettingNames.DuplicatesThumbnailSize] = ("64", IsThumbnailSize)
    };

    /// <summary>The default of every known setting, by name.</summary>
    public static IEnumerable<KeyValuePair<string, string>> Defaults => all.Select(pair => KeyValuePair.Create(pair.Key, pair.Value.Default));

    /// <summary>Whether <paramref name="name"/> is a known setting.</summary>
    /// <param name="name">The name to check.</param>
    /// <returns><see langword="true"/> for a name in <see cref="SettingNames"/>.</returns>
    public static bool IsKnown(string name) => all.ContainsKey(name);

    /// <summary>Whether <paramref name="value"/> fits the known setting <paramref name="name"/>.</summary>
    /// <param name="name">A name for which <see cref="IsKnown"/> is <see langword="true"/>.</param>
    /// <param name="value">The value to check.</param>
    /// <returns><see langword="true"/> when the value is accepted for the setting.</returns>
    public static bool IsValid(string name, string value) => all[name].IsValid(value);

    private static bool IsLanguageTag(string value) => LanguageTag().IsMatch(value);

    [GeneratedRegex("^[a-z]{2,3}-[A-Z]{2}$")]
    private static partial Regex LanguageTag();

    private static bool IsExtraParallelOperations(string value) => int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var extra) && SettingNames.ExtraParallelOperationsAllowedValues.Contains(extra);

    private static bool IsAccountIdList(string value) => value.Length == 0 || value.Split(',').All(id => Guid.TryParse(id, out _));

    private static bool IsThumbnailSize(string value) => int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var size) && size is >= 48 and <= 256 && size % 16 == 0;

    private static bool IsPositiveWholeNumber(string value) => int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var days) && days >= 1;
}
