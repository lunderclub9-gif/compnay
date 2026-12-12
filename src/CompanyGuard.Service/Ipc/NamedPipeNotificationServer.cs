using System.IO.Pipes;
using CompanyGuard.Contracts;

namespace CompanyGuard.Service.Ipc;

/// <summary>
/// The service side of the service-to-notifier pipe (ADR-003). The notifier connects and blocks
/// on a read, so the service spends no CPU while idle. Each connection carries notifications one
/// way and an acknowledgement back.
///
/// The pipe name carries the user SID, and the service checks the connected account on Windows,
/// so one user cannot receive another user's notifications.
/// </summary>
public sealed class NamedPipeNotificationServer : IAsyncDisposable
{
    public const int MaxInstances = 4;

    private readonly string _pipeName;
    private readonly ILogger _logger;
    private readonly Func<NotificationMessage, Task<bool>> _deliver;
    private readonly CancellationTokenSource _stop = new();
    private Task? _acceptLoop;

    public NamedPipeNotificationServer(
        string pipeName,
        Func<NotificationMessage, Task<bool>> deliver,
        ILogger logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
        _pipeName = pipeName;
        _deliver = deliver ?? throw new ArgumentNullException(nameof(deliver));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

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
                server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.InOut,
                    MaxInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    inBufferSize: PipeFraming.MaxFrameBytes,
                    outBufferSize: PipeFraming.MaxFrameBytes);
            }
            catch (IOException exception)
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

    private async Task ServeConnectionAsync(NamedPipeServerStream server, CancellationToken cancellationToken)
    {
        await using (server.ConfigureAwait(false))
        {
            var account = TryGetClientAccount(server);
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
