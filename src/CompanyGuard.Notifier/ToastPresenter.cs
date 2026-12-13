using System.Security;
using CompanyGuard.Contracts;
using Microsoft.Windows.AppNotifications;

namespace CompanyGuard.Notifier;

/// <summary>
/// Shows a notification through the Windows App SDK app-notification API
/// (<see cref="AppNotificationManager"/>), which is the supported path for an unpackaged desktop
/// process. The legacy <c>Windows.UI.Notifications</c> toast API is not used.
///
/// Registration rules that this class follows:
/// - <see cref="AppNotificationManager.NotificationInvoked"/> is wired before <see cref="Register"/>.
/// - <see cref="Register"/> runs once, at start-up, in the interactive user session.
/// - <see cref="Unregister"/> runs at shutdown, so a stopped notifier leaves no COM registration.
/// A refusal from Windows is reported to the service, never swallowed.
/// </summary>
public sealed class ToastPresenter : IDisposable
{
    private readonly AppNotificationManager _manager = AppNotificationManager.Default;
    private readonly Action<AppNotificationActivatedEventArgs> _onActivated;
    private bool _registered;

    public ToastPresenter(Action<AppNotificationActivatedEventArgs> onActivated)
    {
        _onActivated = onActivated ?? throw new ArgumentNullException(nameof(onActivated));
    }

    /// <summary>True when Windows reports that app notifications are available on this machine.</summary>
    public bool IsSupported
    {
        get
        {
            try
            {
                return AppNotificationManager.IsSupported();
            }
            catch (InvalidOperationException)
            {
                return false;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Registers the process with the notification platform. For an unpackaged app this also
    /// creates the COM registration Windows uses to activate the process from a notification.
    /// </summary>
    public void Register()
    {
        if (_registered)
        {
            return;
        }

        if (!IsSupported)
        {
            throw new InvalidOperationException(
                "La plateforme de notifications Windows App SDK n'est pas disponible sur ce poste.");
        }

        _manager.NotificationInvoked += (_, args) => _onActivated(args);
        _manager.Register();
        _registered = true;
    }

    /// <summary>Removes the registration. Safe to call when registration never happened.</summary>
    public void Unregister()
    {
        if (!_registered)
        {
            return;
        }

        try
        {
            _manager.Unregister();
        }
        finally
        {
            _registered = false;
        }
    }

    public bool Show(NotificationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (string.IsNullOrWhiteSpace(message.Title))
        {
            return false;
        }

        try
        {
            _manager.Show(new AppNotification(BuildXml(message)));
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return false;
        }
    }

    public void Dispose() => Unregister();

    /// <summary>Builds the notification payload. Every value is escaped; no markup is trusted.</summary>
    public static string BuildXml(NotificationMessage message)
    {
        var title = SecurityElement.Escape(message.Title) ?? string.Empty;
        var body = SecurityElement.Escape(message.Body) ?? string.Empty;
        var launch = SecurityElement.Escape(message.Route) ?? string.Empty;

        return $"""
            <toast launch="{launch}" activationType="foreground" displayTimestamp="{DateTimeOffset.UtcNow:O}">
              <visual>
                <binding template="ToastGeneric">
                  <text>{title}</text>
                  <text>{body}</text>
                </binding>
              </visual>
              <audio silent="true" />
            </toast>
            """;
    }
}
