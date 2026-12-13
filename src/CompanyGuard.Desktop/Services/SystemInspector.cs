using System.Diagnostics;
using System.IO;

namespace CompanyGuard.Desktop.Services;

public enum ProtectionState
{
    Unknown = 0,
    On = 1,
    Off = 2,
}

/// <summary>Reads real machine state. Nothing here is simulated.</summary>
public interface ISystemInspector
{
    ProtectionState ReadBitLockerState();
}

/// <summary>
/// Reads the BitLocker state of the system drive through <c>manage-bde</c>, which ships with
/// Windows. A missing tool or an unreadable answer is reported as unknown, never as "on".
/// </summary>
public sealed class WindowsSystemInspector : ISystemInspector
{
    public ProtectionState ReadBitLockerState()
    {
        if (!OperatingSystem.IsWindows())
        {
            return ProtectionState.Unknown;
        }

        try
        {
            var systemDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var startInfo = new ProcessStartInfo("manage-bde.exe")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add("-status");
            startInfo.ArgumentList.Add(systemDrive);

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return ProtectionState.Unknown;
            }

            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(TimeSpan.FromSeconds(15));

            if (output.Contains("Protection On", StringComparison.OrdinalIgnoreCase) ||
                output.Contains("Protection activée", StringComparison.OrdinalIgnoreCase))
            {
                return ProtectionState.On;
            }

            if (output.Contains("Protection Off", StringComparison.OrdinalIgnoreCase) ||
                output.Contains("Protection désactivée", StringComparison.OrdinalIgnoreCase))
            {
                return ProtectionState.Off;
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }

        return ProtectionState.Unknown;
    }
}
