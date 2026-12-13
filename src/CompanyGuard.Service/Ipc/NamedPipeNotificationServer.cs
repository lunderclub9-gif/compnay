using System.IO.Pipes;
using CompanyGuard.Contracts;

namespace CompanyGuard.Service.Ipc;

/// <summary>
/// The service side of the service-to-notifier pipe (ADR-003). The notifier connects and blocks
/// on a read, so the service spends no CPU while idle. Each connection carries notifications one
/// way and an acknowledgement back.
///
/// The pipe name carries the user SID, the pipe carries a DACL that grants only the service
/// account and the intended interactive user, and the connected identity is verified on Windows.
/// A connection from any other account is closed before a single frame is read.
/// </summary>
public sealed class NamedPipeNotificationServer : IAsyncDisposable
{
    public const int MaxInstances = 4;

    private readonly string _pipeName;
    private readonly ILogger _logger;
    private readonly Func<NotificationMessage, Task<bool>> _deliver;
    private readonly NotificationPipePolicy? _policy;
    private readonly CancellationTokenSource _stop = new();
    private Task? _acceptLoop;

    /// <param name="policy">
    /// Who may connect. Without a policy the server runs unprotected, which is only acceptable on a
    /// development host; the production host always supplies one (see <see cref="NotificationPipePolicy"/>).
    /// </param>
    public NamedPipeNotificationServer(
        string pipeName,
        Func<NotificationMessage, Task<bool>> deliver,
        ILogger logger,
        NotificationPipePolicy? policy = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
        _pipeName = pipeName;
        _deliver = deliver ?? throw new ArgumentNullException(nameof(deliver));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _policy = policy;
    }

    /// <summary>True when the pipe checks the connecting identity and carries a DACL.</summary>
    public bool IsPolicyEnforced => _policy is not null;

    /// <summary>Number of connections refused by the identity check. Diagnostic only.</summary>
    public int RefusedConnections { get; private set; }

    /// <summary>Pipe name for one user account. The SID keeps users apart.</summary>
    public static string ForUser(string userSid)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userSid);
        return $"companyguard.notify.{userSid}";
    }

    public bool IsRunning => _acceptLoop is { IsCompleted: false };

    public string PipeName => _pipeName;

    public void Start()
    {
        _acceptLoop ??= Task.Run(() => AcceptLoopAsync(_stop.Token));
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_acceptLoop is not null)
        {
            try
            {
                await _acceptLoop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        _stop.Dispose();
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream server;
            try
            {
                server = CreateServer();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                _logger.LogWarning(exception, "Notification pipe instance cannot be created; retrying.");
                await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken).ConfigureAwait(false);
                continue;
            }

            try
            {
                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                await server.DisposeAsync().ConfigureAwait(false);
                break;
            }
            catch (IOException exception)
            {
                _logger.LogWarning(exception, "Notification pipe connection failed.");
                await server.DisposeAsync().ConfigureAwait(false);
                continue;
            }

            _ = ServeConnectionAsync(server, cancellationToken);
        }
    }

    private NamedPipeServerStream CreateServer()
    {
        if (_policy is not null && OperatingSystem.IsWindows())
        {
            var security = NotificationPipeSecurity.CreatePipeSecurity(_policy);
            return NotificationPipeSecurity.CreateServer(_pipeName, MaxInstances, security);
        }

        return new NamedPipeServerStream(
            _pipeName,
            PipeDirection.InOut,
            MaxInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: PipeFraming.MaxFrameBytes,
            outBufferSize: PipeFraming.MaxFrameBytes);
    }

    private async Task ServeConnectionAsync(NamedPipeServerStream server, CancellationToken cancellationToken)
    {
        await using (server.ConfigureAwait(false))
        {
            var account = TryGetClientAccount(server);

            if (_policy is not null)
            {
                // A client that will not let the service read its account (impersonation level
                // None) is refused: an unverified connection is not accepted.
                var connectedSid = NotificationPipeSecurity.ConnectedUserSid(server);
                if (!NotificationPipeSecurity.IsAuthorized(connectedSid, _policy.InteractiveUserSid))
                {
                    RefusedConnections++;
                    _logger.LogWarning(
                        "Notification pipe connection from {Account} refused: the account is not the intended user.",
                        account ?? "unknown");
                    return;
                }
            }

            _logger.LogInformation("Notifier connected as {Account}.", account ?? "unknown");

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    var frame = await PipeFraming.ReadFrameAsync(server, cancellationToken).ConfigureAwait(false);
                    if (frame is null)
                    {
                        break;
                    }

                    NotificationMessage? message;
                    try
                    {
                        message = PipeMessages.Deserialize<NotificationMessage>(frame);
                    }
                    catch (System.Text.Json.JsonException)
                    {
                        _logger.LogWarning("A notifier frame is not valid JSON; closing the connection.");
                        break;
                    }

                    if (message is null)
                    {
                        break;
                    }

                    var delivered = await _deliver(message).ConfigureAwait(false);
                    var ack = new NotificationAck(message.Id, delivered, delivered ? null : "La notification n'a pas pu être affichée.");
                    await PipeFraming.WriteFrameAsync(server, PipeMessages.Serialize(ack), cancellationToken).ConfigureAwait(false);
                }
            }
            catch (EndOfStreamException)
            {
                _logger.LogWarning("The notifier closed the pipe inside a frame.");
            }
            catch (IOException)
            {
                // The notifier went away. This is normal at sign-out.
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    /// <summary>
    /// Windows reports the connected account on a byte-mode pipe. On other hosts the check is not
    /// available, and the caller must not rely on it.
    /// </summary>
    private static string? TryGetClientAccount(NamedPipeServerStream server)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            return server.GetImpersonationUserName();
        }
        catch (IOException)
        {
            return null;
        }
        catch (PlatformNotSupportedException)
        {
            return null;
        }
    }
}
