using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using CompanyGuard.Contracts;
using CompanyGuard.Service.Configuration;
using CompanyGuard.Service.Ipc;
using CompanyGuard.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CompanyGuard.Service.Tests;

/// <summary>The access decision itself is pure, so it is checked on every host.</summary>
public sealed class NotificationPipeAccessDecisionTests
{
    [Fact]
    public void OnlyTheIntendedSidIsAuthorized()
    {
        const string allowed = "S-1-5-21-1111-2222-3333-1001";

        Assert.True(NotificationPipeSecurity.IsAuthorized(allowed, allowed));
        Assert.True(NotificationPipeSecurity.IsAuthorized(allowed.ToLowerInvariant(), allowed));
        Assert.False(NotificationPipeSecurity.IsAuthorized("S-1-5-21-1111-2222-3333-1002", allowed));
        Assert.False(NotificationPipeSecurity.IsAuthorized(null, allowed));
        Assert.False(NotificationPipeSecurity.IsAuthorized(allowed, null));
        Assert.False(NotificationPipeSecurity.IsAuthorized(string.Empty, allowed));
        Assert.False(NotificationPipeSecurity.IsAuthorized(" ", " "));
    }

    [Fact]
    public async Task APipeWithoutAPolicyStillWorks()
    {
        var pipeName = "companyguard.test." + Guid.NewGuid().ToString("N");
        await using var server = new NamedPipeNotificationServer(
            pipeName,
            _ => Task.FromResult(true),
            NullLogger.Instance);

        Assert.False(server.IsPolicyEnforced);

        server.Start();
        using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        await client.ConnectAsync(15000, CancellationToken.None);
        await PipeFraming.WriteFrameAsync(
            client,
            PipeMessages.Serialize(new NotificationMessage("n-1", "Titre", "Corps", null, null)),
            CancellationToken.None);

        var ack = PipeMessages.Deserialize<NotificationAck>((await PipeFraming.ReadFrameAsync(client, CancellationToken.None))!);
        Assert.True(ack!.Delivered);
    }
}

/// <summary>
/// The DACL and the identity check need Windows. These tests run on the Windows CI job and are
/// reported as skipped everywhere else.
/// </summary>
public sealed class WindowsNotificationPipeSecurityTests
{
    [WindowsOnlyFact]
    public void TheDaclGrantsOnlyTheServiceAccountAndTheIntendedUser()
    {
        var policy = NotificationPipePolicy.ForCurrentProcess(CurrentUserSid());
        var security = NotificationPipeSecurity.CreatePipeSecurity(policy);
        var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<PipeAccessRule>().ToList();

        Assert.Contains(rules, rule =>
            rule.AccessControlType == AccessControlType.Allow
            && rule.IdentityReference.Value == policy.InteractiveUserSid
            && rule.PipeAccessRights.HasFlag(PipeAccessRights.ReadWrite));

        Assert.DoesNotContain(rules, rule =>
            rule.AccessControlType == AccessControlType.Allow
            && (rule.IdentityReference.Value == new SecurityIdentifier(WellKnownSidType.WorldSid, null).Value
                || rule.IdentityReference.Value == new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null).Value
                || rule.IdentityReference.Value == new SecurityIdentifier(WellKnownSidType.AnonymousSid, null).Value));

        Assert.Contains(rules, rule =>
            rule.AccessControlType == AccessControlType.Deny
            && rule.IdentityReference.Value == new SecurityIdentifier(WellKnownSidType.NetworkSid, null).Value);

        // Administrators may inspect the pipe but do not get the data path.
        Assert.Contains(rules, rule =>
            rule.AccessControlType == AccessControlType.Allow
            && rule.IdentityReference.Value == new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null).Value
            && !rule.PipeAccessRights.HasFlag(PipeAccessRights.ReadWrite));
    }

    [WindowsOnlyFact]
    public async Task AnAuthorizedClientIsAcceptedAndItsSidIsRead()
    {
        var sid = CurrentUserSid();
        var pipeName = "companyguard.test." + Guid.NewGuid().ToString("N");
        var policy = NotificationPipePolicy.ForCurrentProcess(sid);

        await using var server = new NamedPipeNotificationServer(
            pipeName,
            _ => Task.FromResult(true),
            NullLogger.Instance,
            policy);

        Assert.True(server.IsPolicyEnforced);
        server.Start();

        using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        await client.ConnectAsync(5000, CancellationToken.None);
        await PipeFraming.WriteFrameAsync(
            client,
            PipeMessages.Serialize(new NotificationMessage("n-2", "Titre", "Corps", null, null)),
            CancellationToken.None);

        var frame = await PipeFraming.ReadFrameAsync(client, CancellationToken.None);
        var ack = PipeMessages.Deserialize<NotificationAck>(frame!);

        Assert.True(ack!.Delivered);
        Assert.Equal(0, server.RefusedConnections);
    }

    [WindowsOnlyFact]
    public async Task AClientWhoseSidIsNotTheConfiguredUserIsRejected()
    {
        var pipeName = "companyguard.test." + Guid.NewGuid().ToString("N");

        // A valid-looking SID that is not the current user: the DACL still lets the current
        // process open the pipe only because the service account is the current account here.
        var policy = NotificationPipePolicy.ForCurrentProcess("S-1-5-21-9999-9999-9999-1001");

        await using var server = new NamedPipeNotificationServer(
            pipeName,
            _ => Task.FromResult(true),
            NullLogger.Instance,
            policy);
        server.Start();

        using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        await client.ConnectAsync(5000, CancellationToken.None);

        // The server closes the connection before reading a frame.
        var frame = await PipeFraming.ReadFrameAsync(client, CancellationToken.None);
        Assert.Null(frame);
        Assert.Equal(1, server.RefusedConnections);
    }

    [WindowsOnlyFact]
    public async Task AClientThatRefusesToIdentifyItselfIsRefused()
    {
        var pipeName = "companyguard.test." + Guid.NewGuid().ToString("N");
        await using var server = new NamedPipeNotificationServer(
            pipeName,
            _ => Task.FromResult(true),
            NullLogger.Instance,
            NotificationPipePolicy.ForCurrentProcess(CurrentUserSid()));
        server.Start();

        // The four-argument constructor asks for TokenImpersonationLevel.None, so the service
        // cannot read the account behind the connection. That is refused, not guessed.
        using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000, CancellationToken.None);

        try
        {
            Assert.Null(await PipeFraming.ReadFrameAsync(client, CancellationToken.None));
        }
        catch (IOException)
        {
        }

        Assert.Equal(1, server.RefusedConnections);
    }

    [WindowsOnlyFact]
    public async Task TheConnectedSidMatchesTheCurrentUser()
    {
        var pipeName = "companyguard.test." + Guid.NewGuid().ToString("N");
        var security = NotificationPipeSecurity.CreatePipeSecurity(
            NotificationPipePolicy.ForCurrentProcess(CurrentUserSid()));

        await using var server = NotificationPipeSecurity.CreateServer(pipeName, 1, security);
        using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        var connecting = client.ConnectAsync(5000, CancellationToken.None);
        await server.WaitForConnectionAsync(CancellationToken.None);
        await connecting;

        Assert.Equal(CurrentUserSid(), NotificationPipeSecurity.ConnectedUserSid(server));
    }

    private static string CurrentUserSid() =>
        WindowsIdentity.GetCurrent().User?.Value ?? throw new InvalidOperationException("No user SID.");
}
