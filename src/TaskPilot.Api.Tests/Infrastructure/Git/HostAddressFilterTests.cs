using System.Net;
using TaskPilot.Infrastructure.Git;

namespace TaskPilot.Api.Tests.Infrastructure.Git;

public sealed class HostAddressFilterTests
{
    // The first and last address of every blocked range, with a few well-known ones.
    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("0.255.255.255")]
    [InlineData("10.0.0.0")]
    [InlineData("10.255.255.255")]
    [InlineData("100.64.0.0")]
    [InlineData("100.127.255.255")]
    [InlineData("127.0.0.1")]
    [InlineData("127.255.255.255")]
    [InlineData("169.254.0.0")]
    [InlineData("169.254.169.254")]
    [InlineData("169.254.255.255")]
    [InlineData("172.16.0.0")]
    [InlineData("172.17.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.0.0.1")]
    [InlineData("192.0.2.1")]
    [InlineData("192.88.99.1")]
    [InlineData("192.168.0.0")]
    [InlineData("192.168.65.2")]
    [InlineData("192.168.255.255")]
    [InlineData("198.18.0.0")]
    [InlineData("198.19.255.255")]
    [InlineData("198.51.100.1")]
    [InlineData("203.0.113.1")]
    [InlineData("224.0.0.1")]
    [InlineData("239.255.255.255")]
    [InlineData("240.0.0.1")]
    [InlineData("255.255.255.255")]
    public void ABlockedIPv4AddressIsRefusedAlsoWhenMappedIntoIPv6(string text)
    {
        var address = IPAddress.Parse(text);

        Assert.True(HostAddressFilter.IsBlocked(address));
        Assert.True(HostAddressFilter.IsBlocked(address.MapToIPv6()));
    }

    [Theory]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("::127.0.0.1")]
    [InlineData("64:ff9b::7f00:1")]
    [InlineData("100::1")]
    [InlineData("fc00::1")]
    [InlineData("fdff:ffff:ffff:ffff:ffff:ffff:ffff:ffff")]
    [InlineData("fe80::1")]
    [InlineData("febf:ffff::1")]
    [InlineData("fe80::1%3")]
    [InlineData("fec0::1")]
    [InlineData("ff00::1")]
    [InlineData("ff02::1")]
    [InlineData("2001::1")]
    [InlineData("2001:2::1")]
    [InlineData("2001:10::1")]
    [InlineData("2001:20::1")]
    [InlineData("2001:db8::1")]
    [InlineData("2002:7f00:1::1")]
    [InlineData("3fff::1")]
    [InlineData("4000::1")]
    public void ABlockedIPv6AddressIsRefused(string text) =>
        Assert.True(HostAddressFilter.IsBlocked(IPAddress.Parse(text)));

    // Public addresses, including the neighbours of the blocked ranges.
    [Theory]
    [InlineData("1.1.1.1")]
    [InlineData("8.8.8.8")]
    [InlineData("9.255.255.255")]
    [InlineData("11.0.0.0")]
    [InlineData("100.63.255.255")]
    [InlineData("100.128.0.0")]
    [InlineData("126.255.255.255")]
    [InlineData("128.0.0.0")]
    [InlineData("140.82.121.4")]
    [InlineData("169.253.255.255")]
    [InlineData("169.255.0.0")]
    [InlineData("172.15.255.255")]
    [InlineData("172.32.0.0")]
    [InlineData("192.167.255.255")]
    [InlineData("192.169.0.0")]
    [InlineData("198.17.255.255")]
    [InlineData("198.20.0.0")]
    [InlineData("223.255.255.255")]
    [InlineData("::ffff:140.82.121.4")]
    [InlineData("2606:4700:4700::1111")]
    [InlineData("2620:100:6040::1")]
    [InlineData("2a00:1450:4001:80b::200e")]
    public void APublicAddressIsAllowed(string text) =>
        Assert.False(HostAddressFilter.IsBlocked(IPAddress.Parse(text)));

    [Fact]
    public async Task ThePublicAnswerOfTheResolverIsWhatGetsConnectedTo()
    {
        var resolver = new FakeResolver
        {
            Answer = _ => [IPAddress.Parse("140.82.121.4"), IPAddress.Parse("2606:4700:4700::1111")],
        };

        var addresses = await new PinnedConnector(resolver).ResolveAllowedAsync("github.com", CancellationToken.None);

        Assert.Equal(["140.82.121.4", "2606:4700:4700::1111"], addresses.Select(a => a.ToString()));
        Assert.Equal("github.com", Assert.Single(resolver.Asked));
    }

    [Fact]
    public async Task ConnectingToAHostWithAnInwardAddressIsRefusedBeforeAnySocket()
    {
        var resolver = new FakeResolver { Answer = _ => [IPAddress.Loopback] };

        await Assert.ThrowsAsync<HostNotAllowedException>(
            async () => await new PinnedConnector(resolver).ConnectAsync(
                new DnsEndPoint("localhost.example.com", 443), CancellationToken.None));
    }
}
