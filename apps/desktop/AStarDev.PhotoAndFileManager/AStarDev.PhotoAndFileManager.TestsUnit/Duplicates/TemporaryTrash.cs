using System.Runtime.Versioning;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.Wallpaper;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Duplicates;

/// <summary>A temporary folder with files to remove and a stand-in for <c>gio</c> that moves them to another temporary folder, so no test touches the user's trash.</summary>
[SupportedOSPlatform("linux")]
internal sealed class TemporaryTrash : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("photo-trash-").FullName;

    public TemporaryTrash()
    {
        _ = Directory.CreateDirectory(Trash);
        // Refuses a file named "stuck" and, for one named "ignored", claims success but does nothing.
        // Changes keep.pdf when it moves a file named "edits", and holds one named "waits" until OpenGate.
        Script($"case \"$3\" in *stuck*) echo 'No trash on this drive' >&2; exit 1;; *ignored*) exit 0;; *edits*) printf edited > '{PathOf("keep.pdf")}';; *waits*) while [ ! -e '{Gate}' ]; do sleep 0.02; done;; esac\n[ \"$1 $2\" = 'trash --' ] && mv -- \"$3\" '{Trash}/'");
        Remover = new DuplicateRemover(new ProcessRunner(), NullLogger<DuplicateRemover>.Instance, Tool);
    }

    public DuplicateRemover Remover { get; }

    /// <summary>The names of the files in the trash.</summary>
    public IEnumerable<string> Trashed => Directory.GetFiles(Trash).Select(file => Path.GetFileName(file)).Order(StringComparer.Ordinal);

    private string Gate => Path.Combine(root, "gate");

    private string Trash => Path.Combine(root, "trash");

    private string Tool => Path.Combine(root, "fake-gio");

    /// <summary>The absolute path of a file in the folder.</summary>
    public string PathOf(string name) => Path.Combine(root, "files", name);

    /// <summary>Writes a file and returns its absolute path.</summary>
    public string Write(string name, string content)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(PathOf(name))!);
        File.WriteAllText(PathOf(name), content);

        return PathOf(name);
    }

    /// <summary>Lets the move of a file named "waits" go on.</summary>
    public void OpenGate() => File.WriteAllText(Gate, string.Empty);

    public void Dispose() => Directory.Delete(root, recursive: true);

    private void Script(string body)
    {
        File.WriteAllText(Tool, $"#!/bin/sh\n{body}\n");
        File.SetUnixFileMode(Tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
