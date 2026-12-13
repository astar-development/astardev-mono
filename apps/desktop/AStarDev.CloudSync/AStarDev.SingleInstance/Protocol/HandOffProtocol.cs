using System.Net.Sockets;
using System.Text;

namespace AStarDev.SingleInstance;

/// <summary>The one-line messages a second launch and the running instance exchange.</summary>
internal static class HandOffProtocol
{
    private const int MaxMessageBytes = 32;

    /// <summary>The request a second launch sends.</summary>
    public const string ShowRequest = "show";

    /// <summary>The request a second launch sends: <see cref="ShowRequest"/>, then a space and <paramref name="target"/> when there is one.</summary>
    /// <param name="target">What to show, already checked by <see cref="SingleInstanceOptions.ShowTarget"/>; none just shows the window.</param>
    public static string ShowRequestFor(string? target) => target is null ? ShowRequest : $"{ShowRequest} {target}";

    /// <summary>Reads a request made by <see cref="ShowRequestFor"/>.</summary>
    /// <param name="message">The request received.</param>
    /// <returns>Whether it is a show request; <paramref name="target"/> is what it asks to show, or null.</returns>
    public static bool TryReadShowRequest(string message, out string? target)
    {
        target = message.StartsWith(ShowRequest + " ", StringComparison.Ordinal) ? message[(ShowRequest.Length + 1)..] : null;

        return message == ShowRequest || target is not null;
    }

    /// <summary>The answer the running instance sends.</summary>
    public const string Acknowledgement = "ok";

    /// <summary>Creates an unbound Unix domain stream socket.</summary>
    public static Socket CreateSocket() => new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

    /// <summary>Creates a socket listening on the path, readable and writable by the owner only on Unix; the socket is disposed again if it cannot bind or be restricted.</summary>
    /// <param name="socketPath">The socket file path.</param>
    public static Socket CreateListener(string socketPath)
    {
        using var candidate = new SocketOwner(CreateSocket());
        candidate.Socket.Bind(new UnixDomainSocketEndPoint(socketPath));
        RestrictToOwner(socketPath);
        candidate.Socket.Listen();

        return candidate.Release();
    }

    private static void RestrictToOwner(string socketPath)
    {
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(socketPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    /// <summary>Sends one message.</summary>
    /// <param name="socket">The connected socket.</param>
    /// <param name="message">The message.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    public static async Task SendAsync(Socket socket, string message, CancellationToken cancellationToken) => _ = await socket.SendAsync(Encoding.ASCII.GetBytes(message + "\n"), SocketFlags.None, cancellationToken).ConfigureAwait(false);

    /// <summary>Receives one message.</summary>
    /// <param name="socket">The connected socket.</param>
    /// <param name="cancellationToken">Cancels the receive.</param>
    public static async Task<string> ReceiveAsync(Socket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxMessageBytes];
        var received = await socket.ReceiveAsync(buffer, SocketFlags.None, cancellationToken).ConfigureAwait(false);

        return Encoding.ASCII.GetString(buffer, 0, received).Trim();
    }
}
