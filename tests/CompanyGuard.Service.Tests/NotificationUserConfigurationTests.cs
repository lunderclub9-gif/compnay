using CompanyGuard.Service.Configuration;
using Xunit;

namespace CompanyGuard.Service.Tests;

public sealed class NotificationUserConfigurationTests
{
    [Fact]
    public void TheEnvironmentVariableWinsAndIsTrimmed()
    {
        var resolved = NotificationUserConfiguration.Resolve(
            _ => "  S-1-5-21-1-2-3-1001  ",
            () => "S-1-5-21-9-9-9-1009");

        Assert.Equal("S-1-5-21-1-2-3-1001", resolved);
    }

    [Fact]
    public void TheRegistryValueIsTheFallback()
    {
        var resolved = NotificationUserConfiguration.Resolve(_ => null, () => "S-1-5-21-9-9-9-1009");

        Assert.Equal("S-1-5-21-9-9-9-1009", resolved);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NothingConfiguredMeansNoUser(string? value)
    {
        Assert.Null(NotificationUserConfiguration.Resolve(_ => value, () => value));
    }

    [Fact]
    public void ThereIsNoFallbackWhenTheRegistryCannotBeRead()
    {
        Assert.Null(NotificationUserConfiguration.Resolve(_ => string.Empty, () => null));
    }
}
