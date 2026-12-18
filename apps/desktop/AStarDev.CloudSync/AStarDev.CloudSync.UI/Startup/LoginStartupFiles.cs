using System.Text;
using System.Text.RegularExpressions;
using AStarDev.CloudSync.UI.Tray;

namespace AStarDev.CloudSync.UI.Startup;

/// <summary>
/// The daemon's systemd user unit and the desktop client's XDG autostart entry that starting CloudSync at login writes.
/// Both start with <see cref="Marker"/>, so CloudSync only ever changes or deletes files it wrote itself.
/// </summary>
internal static partial class LoginStartupFiles
{
    /// <summary>The unit's file name, the same as the hand-installed unit in <c>deploy/systemd</c>.</summary>
    public const string UnitName = "astardev-cloudsync.service";

    /// <summary>The autostart entry's file name.</summary>
    public const string EntryName = "astardev-cloudsync.desktop";

    /// <summary>The first line of every file CloudSync writes; a comment in both a unit and a desktop entry.</summary>
    public const string Marker = "# Written by AStarDev CloudSync's start at login option; turning the option off deletes this file.";

    /// <summary>Whether <paramref name="path"/> exists and CloudSync wrote it.</summary>
    /// <param name="path">The file.</param>
    public static bool IsOurs(string path) => File.Exists(path) && File.ReadLines(path).FirstOrDefault() == Marker;

    /// <summary>The unit from <c>deploy/systemd/astardev-cloudsync.service</c>, running the daemon by its absolute <paramref name="daemon"/> path instead of <c>%h</c>.</summary>
    /// <param name="daemon">The daemon's assembly.</param>
    public static string Unit(string daemon)
        => $"""
            {Marker}
            [Unit]
            Description=AStarDev CloudSync daemon
            After=network-online.target
            Wants=network-online.target

            [Service]
            Type=exec
            ExecStart=/usr/bin/env dotnet {SystemdQuoted(daemon)}
            Restart=on-failure
            RestartForceExitStatus=75
            RestartSec=5

            [Install]
            WantedBy=default.target

            """.ReplaceLineEndings("\n");

    /// <summary>The autostart entry that runs <paramref name="command"/>, the desktop client's own command followed by <see cref="TrayStart.Option"/>.</summary>
    /// <param name="command">The program and its arguments.</param>
    public static string AutostartEntry(IReadOnlyList<string> command)
        => $"""
            {Marker}
            [Desktop Entry]
            Type=Application
            Name=AStarDev CloudSync
            Comment=Starts CloudSync in the system tray
            Exec={string.Join(' ', command.Select(ExecQuoted))}
            Terminal=false

            """.ReplaceLineEndings("\n");

    /// <summary>The command that runs this client: <paramref name="processPath"/>, its executable; or, when that is <c>dotnet</c>, <c>dotnet</c> and <paramref name="assemblyPath"/>.</summary>
    /// <param name="processPath">The running process's executable, <see cref="Environment.ProcessPath"/>.</param>
    /// <param name="assemblyPath">The client's assembly.</param>
    public static IReadOnlyList<string> ClientCommand(string processPath, string assemblyPath)
        => Path.GetFileNameWithoutExtension(processPath) == "dotnet" ? [processPath, assemblyPath] : [processPath];

    // A double-quoted systemd word: backslash and quote escaped, % and $ doubled so no specifier or variable is expanded.
    private static string SystemdQuoted(string value)
        => new StringBuilder(value).Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("%", "%%").Replace("$", "$$").Insert(0, '"').Append('"').ToString();

    // Desktop entry Exec: quote the argument and backslash its reserved characters, then escape backslashes again for the string value and double % so no field code is expanded.
    private static string ExecQuoted(string word) => $"\"{ExecReserved().Replace(word, @"\$1")}\"".Replace("\\", "\\\\").Replace("%", "%%");

    [GeneratedRegex(@"([""`$\\])")]
    private static partial Regex ExecReserved();
}
