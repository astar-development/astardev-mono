using System.Text.Json;
using AStarDev.FunctionalParadigm;

namespace AStarDev.Desktop.WindowPlacement;

/// <summary>Reads and writes the JSON file that keeps one window's <see cref="SavedPlacement"/>.</summary>
internal static class PlacementFile
{
    private static readonly JsonSerializerOptions Json = new() { RespectRequiredConstructorParameters = true };

    /// <summary>Reads the placement.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The placement; none when there is no file; or a failure when the file cannot be read or holds no plausible placement.</returns>
    public static Exceptional<Option<SavedPlacement>> Read(string path)
        => Try.Run(() =>
        {
            if (!File.Exists(path)) return Option.None<SavedPlacement>();

            return JsonSerializer.Deserialize<SavedPlacement>(File.ReadAllText(path), Json) is { IsPlausible: true } saved
                ? Option.Some(saved)
                : throw new JsonException("The file holds no plausible window placement.");
        });

    /// <summary>Replaces the file in one step, so a crash part way leaves the previous placement.</summary>
    /// <param name="path">The file; its folder is made when missing.</param>
    /// <param name="saved">The placement.</param>
    /// <returns>Nothing; or a failure when the file cannot be written.</returns>
    public static Exceptional<Unit> Write(string path, SavedPlacement saved)
        => Try.Run(() =>
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(saved, Json));
            File.Move(temporary, path, true);

            return Unit.Instance;
        });
}
