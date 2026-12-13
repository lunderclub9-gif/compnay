using Xunit;

namespace CompanyGuard.TestSupport;

/// <summary>
/// A fact that only runs on Windows. On any other host the run reports it as skipped, so a
/// Windows-only check is never counted as passed on Linux.
/// </summary>
public sealed class WindowsOnlyFactAttribute : FactAttribute
{
    public WindowsOnlyFactAttribute(string? reason = null)
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = reason ?? "Windows only: this check needs a Windows host.";
        }
    }
}
