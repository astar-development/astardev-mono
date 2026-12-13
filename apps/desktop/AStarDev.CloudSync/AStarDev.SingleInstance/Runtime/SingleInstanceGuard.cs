using System.IO.Abstractions;
using System.Net.Sockets;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.SingleInstance;

/// <summary>Claims the lock file and hands off to the running instance over a Unix domain socket.</summary>
/// <param name="logger">Reports hand-off results and lock failures, without paths.</param>
internal sealed class SingleInstanceGuard(ILogger<SingleInstanceGuard> logger) : ISingleInstanceGuard
{
    private const string Location = nameof(SingleInstanceGuard);
    private const string UnexpectedReply = "UnexpectedReply";

    private static readonly HashSet<int> sharingViolationCodes =
    [
        unchecked((int)0x80070020),
        unchecked((int)0x80070021),
        11,
        35,
    ];

    /// <inheritdoc />
    public Task<InstanceClaim> ClaimAsync(SingleInstanceOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var fileSystem = options.DataFolder.FileSystem;
        var lockPath = fileSystem.Path.Join(options.DataFolder.FullName, options.Name + ".lock");
        var socketFile = fileSystem.FileInfo.New(fileSystem.Path.Join(options.DataFolder.FullName, options.Name + ".sock"));

        return Try.Run(() => CreateFolder(options.DataFolder))
            .Match(
                _ => Try.Run(() => (Stream)fileSystem.FileStream.New(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                    .Match(heldLock => Task.FromResult(BecomePrimary(heldLock, socketFile)), exception => HandOffOrFailAsync(exception, socketFile, options, cancellationToken)),
                exception => Task.FromResult(LockUnavailable(exception)));
    }

    private static Unit CreateFolder(IDirectoryInfo folder)
    {
        if (OperatingSystem.IsWindows())
            folder.Create();
        else
            Directory.CreateDirectory(folder.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        return Unit.Instance;
    }

    private InstanceClaim BecomePrimary(Stream heldLock, IFileInfo socketFile)
    {
        _ = Try.Run(() => DeleteStaleSocketFile(socketFile));
        var listener = Listen(socketFile.FullName);
        _ = listener.Match(_ => Unit.Instance, LogHandOffUnavailable);

        return new Primary(PrimaryInstance.Start(heldLock, listener, socketFile, logger));
    }

    private static Unit DeleteStaleSocketFile(IFileInfo socketFile)
    {
        socketFile.Delete();

        return Unit.Instance;
    }

    private static Option<Socket> Listen(string socketPath) => Try.Run(() => HandOffProtocol.CreateListener(socketPath)).Match(Option.Some, _ => Option.None<Socket>());

    private Unit LogHandOffUnavailable()
    {
        SingleInstanceLog.HandOffSocketUnavailable(logger, Location);

        return Unit.Instance;
    }

    private Task<InstanceClaim> HandOffOrFailAsync(Exception exception, IFileInfo socketFile, SingleInstanceOptions options, CancellationToken cancellationToken) =>
        IsHeldByAnotherInstance(exception)
            ? HandOffAsync(socketFile.FullName, options, cancellationToken)
            : Task.FromResult(LockUnavailable(exception));

    private static bool IsHeldByAnotherInstance(Exception exception) => exception.GetType() == typeof(IOException) && sharingViolationCodes.Contains(exception.HResult);

    private async Task<InstanceClaim> HandOffAsync(string socketPath, SingleInstanceOptions options, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(options.HandOffTimeout);
        var answer = await Attempt.RunAsync(() => AskToShowAsync(socketPath, options.ShowTarget, deadline.Token), deadline.Token).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        return answer.Match(reply => reply == HandOffProtocol.Acknowledgement ? HandedOff() : NotAnswered(UnexpectedReply), exception => NotAnswered(exception.GetType().Name));
    }

    private static async Task<string> AskToShowAsync(string socketPath, string? target, CancellationToken cancellationToken)
    {
        using var socket = HandOffProtocol.CreateSocket();
        await socket.ConnectAsync(new UnixDomainSocketEndPoint(socketPath), cancellationToken).ConfigureAwait(false);
        await HandOffProtocol.SendAsync(socket, HandOffProtocol.ShowRequestFor(target), cancellationToken).ConfigureAwait(false);

        return await HandOffProtocol.ReceiveAsync(socket, cancellationToken).ConfigureAwait(false);
    }

    private InstanceClaim HandedOff()
    {
        SingleInstanceLog.HandedOff(logger, Location);

        return new HandedOff();
    }

    private InstanceClaim NotAnswered(string errorType)
    {
        SingleInstanceLog.HandOffNotAnswered(logger, Location, errorType);

        return new NotAnswered();
    }

    private InstanceClaim LockUnavailable(Exception exception)
    {
        SingleInstanceLog.LockUnavailable(logger, Location, exception.GetType().Name);

        return new LockUnavailable();
    }
}
