using CompanyGuard.Service.Hosting;
using Xunit;

namespace CompanyGuard.Service.Tests;

public sealed class StartupStateTests
{
    [Fact]
    public void AnUnconfiguredOptionalNotifierPipeDoesNotBlockServiceReadiness()
    {
        var state = new StartupState("1.0.0", 1)
        {
            DatabaseReady = true,
            CertificateReady = true,
            DataKeyReady = true,
            NotificationPipeRequired = false,
            NotificationPipeReady = false,
        };

        Assert.True(state.Ready);
        Assert.Equal("ok", state.Status);
    }

    [Fact]
    public void AConfiguredNotifierPipeMustBeReadyBeforeServiceIsHealthy()
    {
        var state = new StartupState("1.0.0", 1)
        {
            DatabaseReady = true,
            CertificateReady = true,
            DataKeyReady = true,
            NotificationPipeRequired = true,
            NotificationPipeReady = false,
        };

        Assert.False(state.Ready);
        Assert.Equal("degraded", state.Status);
    }

    [Fact]
    public void AConfiguredAndRunningNotifierPipeAllowsReadiness()
    {
        var state = new StartupState("1.0.0", 1)
        {
            DatabaseReady = true,
            CertificateReady = true,
            DataKeyReady = true,
            NotificationPipeRequired = true,
            NotificationPipeReady = true,
        };

        Assert.True(state.Ready);
    }
}
