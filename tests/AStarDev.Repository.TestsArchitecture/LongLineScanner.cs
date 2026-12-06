using System.Diagnostics;

namespace AStarDev.Repository.TestsArchitecture;

/// <summary>Finds tracked lines longer than <see cref="MaxLineLength"/> characters that could be broken at a space.</summary>
internal static class LongLineScanner
{
    /// <summary>The longest line, in characters, that a tracked file may hold.</summary>
    public const int MaxLineLength = 300;

    /// <summary>Lists every breakable long line in the tracked files of the repository, as <c>file:line</c>.</summary>
    /// <returns>The <c>file:line</c> of each violation, empty when there are none.</returns>
    public static IReadOnlyList<string> ScanRepository()
    {
        var root = RepositoryRoot();

        return [.. TrackedFiles(root).Where(path => !IsExempt(root, path)).SelectMany(path => Scan(path, File.ReadAllText(Path.Combine(root, path))))];
    }

    /// <summary>Lists the breakable long lines in one file's content, as <c>file:line</c>.</summary>
    /// <param name="path">The repository-relative path reported for each violation.</param>
    /// <param name="content">The file's content.</param>
    /// <returns>The <c>file:line</c> of each violation; empty for binary content.</returns>
    public static IEnumerable<string> Scan(string path, string content)
        => content.Contains('\0')
            ? []
            : content.Split('\n').Select((line, index) => (Line: line.TrimEnd('\r'), Number: index + 1)).Where(entry => IsBreakableLongLine(entry.Line)).Select(entry => $"{path}:{entry.Number}");

    /// <summary>Tells whether a repository-relative path is exempt from the line length rule.</summary>
    /// <param name="root">The repository root, used to find the project of a generated XML doc file.</param>
    /// <param name="path">The repository-relative path, with <c>/</c> separators.</param>
    /// <returns><see langword="true"/> for generated code, localisation JSON, lock files, test fixture data and SVG.</returns>
    public static bool IsExempt(string root, string path)
    {
        var folders = path.Split('/')[..^1];
        var name = Path.GetFileName(path);

        return folders.Contains("obj")
            || folders.Contains("bin")
            || (folders.Contains("Migrations") && name.EndsWith(".cs", StringComparison.Ordinal))
            || name.EndsWith(".g.cs", StringComparison.Ordinal)
            || name.EndsWith(".Designer.cs", StringComparison.Ordinal)
            || (folders.Contains("Localisation") && name.EndsWith(".json", StringComparison.Ordinal))
            || name.EndsWith(".lock", StringComparison.Ordinal)
            || name.EndsWith(".lock.json", StringComparison.Ordinal)
            || name == "package-lock.json"
            || (folders.Contains("Fixtures") && !name.EndsWith(".cs", StringComparison.Ordinal))
            || name.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
            || IsGeneratedXmlDocumentation(root, path);
    }

    private static bool IsBreakableLongLine(string line)
    {
        if (line.Length <= MaxLineLength)
        {
            return false;
        }

        var indent = line.Length - line.TrimStart().Length;

        return indent < MaxLineLength && line.IndexOf(' ', indent, MaxLineLength - indent) >= 0;
    }

    // A package's DocumentationFile is written beside its project file on every build.
    private static bool IsGeneratedXmlDocumentation(string root, string path)
        => path.EndsWith(".xml", StringComparison.Ordinal) && File.Exists(Path.Combine(root, Path.ChangeExtension(path, ".csproj")));

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AStarDev.slnx")))
        {
            directory = directory.Parent;
        }

        directory.ShouldNotBeNull("AStarDev.slnx was not found above the test output directory");

        return directory.FullName;
    }

    private static IEnumerable<string> TrackedFiles(string root)
    {
        using var git = Process.Start(new ProcessStartInfo("git", ["ls-files", "-z"]) { WorkingDirectory = root, RedirectStandardOutput = true, UseShellExecute = false });
        git.ShouldNotBeNull("git could not be started to list the tracked files");

        var output = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        git.ExitCode.ShouldBe(0, "git ls-files failed");

        return output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(path => File.Exists(Path.Combine(root, path)));
    }
}
