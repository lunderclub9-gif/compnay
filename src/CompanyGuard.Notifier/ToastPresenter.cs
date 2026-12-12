using System.Security;
using CompanyGuard.Contracts;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace CompanyGuard.Notifier;

/// <summary>
/// Shows a Windows toast through the system notification platform. No window, no custom UI.
/// A refusal from Windows is reported back to the service, never swallowed.
/// </summary>
public sealed class ToastPresenter
{
    private readonly string _aumid;

    public ToastPresenter(string aumid)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(aumid);
        _aumid = aumid;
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
            var document = new XmlDocument();
            document.LoadXml(BuildXml(message));

            var toast = new ToastNotification(document)
            {
                Tag = message.Id.Length <= 16 ? message.Id : message.Id[..16],
            };

            ToastNotificationManager.CreateToastNotifier(_aumid).Show(toast);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Builds the toast XML. Every value is escaped; no markup from a record is trusted.</summary>
    public static string BuildXml(NotificationMessage message)
    {
        var title = SecurityElement.Escape(message.Title) ?? string.Empty;
        var body = SecurityElement.Escape(message.Body) ?? string.Empty;
        var launch = SecurityElement.Escape(message.Route) ?? string.Empty;

        return $"""
            <toast launch="{launch}" activationType="foreground">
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
