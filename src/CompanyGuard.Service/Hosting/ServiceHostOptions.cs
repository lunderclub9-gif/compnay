using System.Net;
using CompanyGuard.Service.Configuration;
using CompanyGuard.Service.Security;

namespace CompanyGuard.Service.Hosting;

/// <summary>Everything the host needs. The program fills it from the environment; tests fill it directly.</summary>
public sealed record ServiceHostOptions
{
    public required GuardPaths Paths { get; init; }

    public required IKeyProtector Protector { get; init; }

    public int LoopbackPort { get; init; } = 7443;

    /// <summary>Set only when LAN pairing is enabled. M1 keeps it null.</summary>
    public int? LanPort { get; init; }

    public IReadOnlyList<string> DnsNames { get; init; } = ["localhost"];

    public IReadOnlyList<IPAddress> IpAddresses { get; init; } = [IPAddress.Loopback];

    public bool EnableNotificationPipe { get; init; } = true;

    public string NotificationPipeName { get; init; } = "companyguard.notify.m1";

    public string[] Args { get; init; } = [];
}

/// <summary>A startup step failed. The service must not start in this state (fail-closed).</summary>
public sealed class ServiceStartupException(string step, Exception innerException)
    : Exception($"La phase de démarrage « {step} » a échoué. Le service ne démarre pas.", innerException)
{
    public string Step { get; } = step;
}
