using System.IO.Pipes;
using System.Security.Principal;
using CompanyGuard.Contracts;
using CompanyGuard.Notifier;

// COMPANY GUARD notifier. One instance per interactive user session.
//
// It has no window, no tray icon and no timer: it blocks on a named pipe read and shows a toast
// when a message arrives. ADR-003, V1.2 §5.2 and §6.2.
//
// M1 SPIKE: this process is the technical validation of the toast path (AUMID registration,
// rendering from an interactive session, memory use). It is not yet the final notification
// architecture. See docs/M1_STATUS.md.

const string Aumid = "CompanyGuard.Notifier";
const string DefaultPipeName = "companyguard.notify.m1";

using var singleInstance = new Mutex(initiallyOwned: true, $@"Local\CompanyGuard.Notifier", out var createdNew);
if (!createdNew)
{
    return 0;
}

NativeMethods.SetCurrentProcessExplicitAppUserModelID(Aumid);

var sid = WindowsIdentity.GetCurrent().User?.Value;
var pipeName = string.IsNullOrEmpty(sid) ? DefaultPipeName : NamedPipeName.ForUser(sid);
using var stop = new CancellationTokenSource();

try
{
    await RunAsync(pipeName, Aumid, stop.Token);
    return 0;
}
catch (Exception exception)
{
    NativeMethods.WriteEventLog("COMPANY GUARD — Notification", $"Le notificateur s'est arrêté : {exception.Message}");
    return 1;
}

static async Task RunAsync(string pipeName, string aumid, CancellationToken cancellationToken)
{
    var presenter = new ToastPresenter(aumid);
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
                var ack = new NotificationAck(message.Id, delivered, delivered ? null : "Windows a refusé la notification.");
                await PipeFraming.WriteFrameAsync(pipe, PipeMessages.Serialize(ack), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            break;
        }
        catch (TimeoutException)
        {
            // The service is not running yet. Wait longer each time; this is not a poll loop.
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
