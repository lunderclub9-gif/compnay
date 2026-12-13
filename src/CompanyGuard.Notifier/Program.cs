using System.IO.Pipes;
using System.Security.Principal;
using CompanyGuard.Contracts;
using CompanyGuard.Notifier;
using Microsoft.Windows.AppNotifications;

// COMPANY GUARD notifier. One instance per interactive user session.
//
// It has no window, no tray icon and no timer: it blocks on a named pipe read and shows a
// notification when a message arrives. ADR-003, V1.2 §5.2 and §6.2.
//
// The notification stack is the Windows App SDK (AppNotificationManager), not the legacy
// Windows.UI.Notifications toast API. Registration happens once at start-up, an activation
// arrives through AppNotificationManager.NotificationInvoked, and Unregister runs at shutdown.
//
// M1 SPIKE: this process validates the notification path on a real Windows session. See
// docs/M1_STATUS.md for what was run and what is still NOT RUN.

const string Aumid = "CompanyGuard.Notifier";

using var singleInstance = new Mutex(initiallyOwned: true, $@"Local\CompanyGuard.Notifier", out var createdNew);
if (!createdNew)
{
    return 0;
}

// The AUMID keeps the Start-menu shortcut identity and the process identity aligned.
NativeMethods.SetCurrentProcessExplicitAppUserModelID(Aumid);

var sid = WindowsIdentity.GetCurrent().User?.Value;
var pipeName = string.IsNullOrEmpty(sid) ? "companyguard.notify.m1" : NamedPipeName.ForUser(sid);
using var stop = new CancellationTokenSource();

try
{
    using var presenter = new ToastPresenter(OnNotificationActivated);
    presenter.Register();

    Console.CancelKeyPress += (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        stop.Cancel();
    };

    await RunAsync(pipeName, presenter, stop.Token);
    presenter.Unregister();
    return 0;
}
catch (Exception exception)
{
    NativeMethods.WriteEventLog("COMPANY GUARD — Notification", $"Le notificateur s'est arrêté : {exception.Message}");
    return 1;
}

// A notification was clicked. M1 records the activation and its arguments; the desktop route
// belongs to the milestone that introduces the window, so nothing is launched from here yet.
static void OnNotificationActivated(AppNotificationActivatedEventArgs args)
{
    var detail = string.IsNullOrWhiteSpace(args.Argument) ? "(sans argument)" : args.Argument;
    NativeMethods.WriteEventLog("COMPANY GUARD — Notification", $"Notification activée : {detail}");
}

static async Task RunAsync(string pipeName, ToastPresenter presenter, CancellationToken cancellationToken)
{
    var delay = TimeSpan.FromSeconds(2);

    while (!cancellationToken.IsCancellationRequested)
    {
        try
        {
            await using var pipe = new NamedPipeClientStream(
                ".",
                pipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous,
                TokenImpersonationLevel.Identification);

            await pipe.ConnectAsync(5000, cancellationToken).ConfigureAwait(false);
            delay = TimeSpan.FromSeconds(2);

            // Blocking read: the process uses no CPU while it waits for the service.
            while (!cancellationToken.IsCancellationRequested)
            {
                var frame = await PipeFraming.ReadFrameAsync(pipe, cancellationToken).ConfigureAwait(false);
                if (frame is null)
                {
                    break;
                }

                var message = PipeMessages.Deserialize<NotificationMessage>(frame);
                if (message is null)
                {
                    continue;
                }

                var delivered = presenter.Show(message);
                var ack = new NotificationAck(
                    message.Id,
                    delivered,
                    delivered ? null : "Windows a refusé la notification.");
                await PipeFraming.WriteFrameAsync(pipe, PipeMessages.Serialize(ack), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            break;
        }
        catch (TimeoutException)
        {
            // The service is not running yet. This is a reconnect backoff, not a poll: each wait
            // blocks and doubles up to 30 seconds while the service is absent.
        }
        catch (IOException)
        {
        }

        try
        {
            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            delay = TimeSpan.FromSeconds(Math.Min(30, delay.TotalSeconds * 2));
        }
        catch (OperationCanceledException)
        {
            break;
        }
    }
}
