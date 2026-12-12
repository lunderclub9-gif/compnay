namespace CompanyGuard.Notifier;

/// <summary>Must match the service side, so both processes meet on the same pipe.</summary>
public static class NamedPipeName
{
    public static string ForUser(string userSid) => $"companyguard.notify.{userSid}";
}
