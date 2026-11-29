using System.Runtime.InteropServices;
using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary><see cref="ILocalIdentityReader"/> that calls libc <c>stat</c> on 64-bit Linux and reads the leading <c>st_dev</c> and <c>st_ino</c> fields, which sit first in the structure on x86-64 and arm64. Any other platform yields no identity.</summary>
internal sealed partial class UnixLocalIdentityReader : ILocalIdentityReader
{
    private const int StatBufferSize = 512;

    /// <inheritdoc/>
    /// <remarks>The identity text is <c>device:inode</c> in decimal, so equal text means the same device and inode.</remarks>
    public Option<LocalIdentity> Read(string fullPath)
        => IsSupported() ? Try.Run(() => ReadStat(fullPath)).Match(identity => identity, _ => Option.None<LocalIdentity>()) : Option.None<LocalIdentity>();

    private static bool IsSupported() => OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture is Architecture.X64 or Architecture.Arm64;

    private static Option<LocalIdentity> ReadStat(string fullPath)
    {
        var buffer = new byte[StatBufferSize];

        return Stat(fullPath, buffer) == 0 ? Option.Some(new LocalIdentity($"{BitConverter.ToUInt64(buffer, 0)}:{BitConverter.ToUInt64(buffer, sizeof(ulong))}")) : Option.None<LocalIdentity>();
    }

    [LibraryImport("libc", EntryPoint = "stat", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Stat(string path, [Out] byte[] buffer);
}
