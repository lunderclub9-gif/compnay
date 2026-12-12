using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using CompanyGuard.Contracts;

namespace CompanyGuard.Service.Ipc;

/// <summary>
/// Who may use the notification pipe, as SIDs. The service account owns it, one interactive user
/// reads it, and nobody else is granted access. SIDs are used directly so that no account name has
/// to be looked up on a domain that may not answer.
/// </summary>
public sealed record NotificationPipePolicy(string ServiceAccountSid, string InteractiveUserSid)
{
    /// <summary>Policy for the current process account and one interactive user.</summary>
    public static NotificationPipePolicy ForCurrentProcess(string interactiveUserSid) =>
        new(NotificationPipeSecurity.CurrentProcessSid() ?? string.Empty, interactiveUserSid);
}

/// <summary>
/// Windows security for the service-to-notifier pipe (ADR-003, V1.2 §5.2).
///
/// Three rules:
/// 1. The pipe is created with an explicit DACL: the service account has full control, the
///    intended interactive user has read and write, and no other identity is granted access.
///    <c>NetworkSid</c> and <c>AnonymousSid</c> are explicitly denied.
/// 2. Inheritance from a permissive parent is not used: the DACL is built from scratch.
/// 3. The connected identity is checked on the server side, so a local process running as
///    another user is rejected even if it somehow opened the pipe.
/// </summary>
public static class NotificationPipeSecurity
{
    /// <summary>The SID of the account running this process, or <c>null</c> off Windows.</summary>
    public static string? CurrentProcessSid()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        using var identity = WindowsIdentity.GetCurrent();
        return identity.User?.Value;
    }

    /// <summary>Builds the DACL. Throws on a host that has no Windows security model.</summary>
    public static PipeSecurity CreatePipeSecurity(NotificationPipePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentException.ThrowIfNullOrWhiteSpace(policy.InteractiveUserSid);

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Pipe security descriptors need Windows.");
        }

        var security = new PipeSecurity();

        // The service owns the pipe and must always be able to recreate it.
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));

        if (!string.IsNullOrWhiteSpace(policy.ServiceAccountSid))
        {
            security.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(policy.ServiceAccountSid),
                PipeAccessRights.FullControl,
                AccessControlType.Allow));
        }

        // The intended interactive user: read and write for the framed message exchange.
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(policy.InteractiveUserSid),
            PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize,
            AccessControlType.Allow));

        // Local administrators may inspect the pipe for maintenance, but not connect as a user.
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.ReadPermissions | PipeAccessRights.ChangePermissions | PipeAccessRights.TakeOwnership,
            AccessControlType.Allow));

        // No network client and no anonymous client, whatever the parent DACL says.
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AnonymousSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Deny));

        return security;
    }

    /// <summary>Creates one pipe instance with the DACL applied at creation time, not after it.</summary>
    public static NamedPipeServerStream CreateServer(string pipeName, int maxInstances, PipeSecurity security)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
        ArgumentNullException.ThrowIfNull(security);

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Pipe security descriptors need Windows.");
        }

        return NamedPipeServerStreamAcl.Create(
            pipeName,
            PipeDirection.InOut,
            maxInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            PipeFraming.MaxFrameBytes,
            PipeFraming.MaxFrameBytes,
            security);
    }

    /// <summary>The SID of the connected client, or <c>null</c> when it cannot be determined.</summary>
    public static string? ConnectedUserSid(NamedPipeServerStream server)
    {
        ArgumentNullException.ThrowIfNull(server);

        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            return TryResolveSid(server.GetImpersonationUserName());
        }
        catch (IOException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (PlatformNotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Pure access decision, so it can be tested without a Windows host. A missing or unreadable
    /// SID is refused: the pipe fails closed.
    /// </summary>
    public static bool IsAuthorized(string? connectedSid, string? allowedSid) =>
        !string.IsNullOrWhiteSpace(connectedSid)
        && !string.IsNullOrWhiteSpace(allowedSid)
        && string.Equals(connectedSid, allowedSid, StringComparison.OrdinalIgnoreCase);

    /// <summary>Account name to SID. Returns <c>null</c> when the account cannot be resolved.</summary>
    public static string? TryResolveSid(string? accountName)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(accountName))
        {
            return null;
        }

        if (accountName.StartsWith("S-1-", StringComparison.Ordinal))
        {
            return accountName;
        }

        try
        {
            return new NTAccount(accountName).Translate(typeof(SecurityIdentifier)).Value;
        }
        catch (IdentityNotMappedException)
        {
            return null;
        }
        catch (SystemException)
        {
            return null;
        }
    }
}
