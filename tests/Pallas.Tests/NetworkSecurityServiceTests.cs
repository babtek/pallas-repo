using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Pallas.Services;

namespace Pallas.Tests;

public class NetworkSecurityServiceTests
{
    [Theory]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public void ValidateTarget_ShouldAllow_DefaultLocalTargets(string target)
    {
        var service = CreateService();

        var result = service.ValidateTarget(target);

        Assert.True(result.IsValid);
        Assert.Equal(target, result.NormalizedTarget);
    }

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("example.com/path")]
    [InlineData("example.com?debug=true")]
    [InlineData("example.com#fragment")]
    [InlineData("bad host")]
    public void ValidateTarget_ShouldReject_UrlLikeOrMalformedTargets(string target)
    {
        var service = CreateService();

        var result = service.ValidateTarget(target);

        Assert.False(result.IsValid);
    }

    [Theory]
    [InlineData("example.com")]
    [InlineData("api.example.co.uk")]
    [InlineData("8.8.8.8")]
    [InlineData("192.168.1.25")]
    public void ValidateTarget_ShouldReject_NonAllowlistedTargetsByDefault(string target)
    {
        var service = CreateService();

        var result = service.ValidateTarget(target);

        Assert.False(result.IsValid);
    }

    [Fact]
    public void ValidateTarget_ShouldAllow_ConfiguredFqdn()
    {
        var service = CreateService(new DiagnosticsOptions
        {
            AllowedHosts = ["example.com"]
        });

        var result = service.ValidateTarget("example.com");

        Assert.True(result.IsValid);
        Assert.Equal(TargetKind.Hostname, result.Kind);
    }

    [Fact]
    public void ValidateTarget_ShouldAllow_LanIp_WhenLanTargetsAreEnabled()
    {
        var service = CreateService(new DiagnosticsOptions
        {
            AllowLanTargets = true
        });

        var result = service.ValidateTarget("192.168.1.25");

        Assert.True(result.IsValid);
        Assert.Equal(TargetKind.IpAddress, result.Kind);
    }

    [Fact]
    public async Task CheckTcpPortAsync_ShouldBlock_NonAllowlistedPorts()
    {
        var service = CreateService();

        var result = await service.CheckTcpPortAsync("localhost", 22);

        Assert.False(result.IsAllowed);
        Assert.False(result.IsOpen);
    }

    private static NetworkSecurityService CreateService(DiagnosticsOptions? options = null) =>
        new(
            Options.Create(options ?? new DiagnosticsOptions()),
            NullLogger<NetworkSecurityService>.Instance);
}
