using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CompanyGuard.Notifier;

/// <summary>
/// The AUMID ties a toast to an application identity. For an unpackaged process, the identifier
/// must be set before the first toast call, and the installer must create a Start menu shortcut
/// that carries the same identifier.
/// </summary>
internal static class NativeMethods
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SetCurrentProcessExplicitAppUserModelIdNative(string appId);

    internal static void SetCurrentProcessExplicitAppUserModelID(string aumid) =>
        SetCurrentProcessExplicitAppUserModelIdNative(aumid);

    /// <summary>Writes one line to the Windows event log. Used only when the notifier stops.</summary>
    internal static void WriteEventLog(string source, string message)
    {
        try
        {
            const string logName = "Application";
            if (!EventLog.SourceExists(source))
            {
                EventLog.CreateEventSource(source, logName);
            }

            EventLog.WriteEntry(source, message, EventLogEntryType.Error);
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // Logging must not fail the shutdown.
        }
    }
}
