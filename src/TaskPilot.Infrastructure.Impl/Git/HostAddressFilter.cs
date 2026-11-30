using System.Net;
using System.Net.Sockets;

namespace TaskPilot.Infrastructure.Git;

/// <summary>Which resolved addresses a repository host must never have (3.5b G2, ADR 0108).</summary>
internal static class HostAddressFilter
{
    // DECISION (WS2): beyond the ranges G2 names, the other special-purpose blocks that are not public hosts are refused too:
    // IETF protocol assignments, the three documentation blocks, the deprecated 6to4 relay anycast, benchmarking and the
    // reserved class E (with the limited broadcast). The Docker bridge networks (172.17.0.0/16 and the other pools in
    // 172.16.0.0/12 and 192.168.0.0/16, including Docker Desktop's 192.168.65.0/24) are inside RFC 1918.
    private static readonly IPNetwork[] BlockedV4 =
    [
        IPNetwork.Parse("0.0.0.0/8"),
        IPNetwork.Parse("10.0.0.0/8"),
        IPNetwork.Parse("100.64.0.0/10"),
        IPNetwork.Parse("127.0.0.0/8"),
        IPNetwork.Parse("169.254.0.0/16"),
        IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.0.0.0/24"),
        IPNetwork.Parse("192.0.2.0/24"),
        IPNetwork.Parse("192.88.99.0/24"),
        IPNetwork.Parse("192.168.0.0/16"),
        IPNetwork.Parse("198.18.0.0/15"),
        IPNetwork.Parse("198.51.100.0/24"),
        IPNetwork.Parse("203.0.113.0/24"),
        IPNetwork.Parse("224.0.0.0/4"),
        IPNetwork.Parse("240.0.0.0/4"),
    ];

    // DECISION (WS2): IPv6 fails closed. Only global unicast (2000::/3) is accepted, which refuses ::, ::1, IPv4-compatible and
    // NAT64 addresses, 100::/64, unique-local fc00::/7, link-local fe80::/10, site-local fec0::/10 and multicast ff00::/8.
    // Inside 2000::/3 the tunnels that carry an IPv4 address (Teredo, 6to4) and the non-routable blocks are refused as well.
    // Rejected: a deny list only, which lets every range nobody thought of through. Cost: a NAT64-only network cannot sync.
    private static readonly IPNetwork GlobalUnicastV6 = IPNetwork.Parse("2000::/3");

    private static readonly IPNetwork[] BlockedV6 =
    [
        IPNetwork.Parse("2001::/32"),
        IPNetwork.Parse("2001:2::/48"),
        IPNetwork.Parse("2001:10::/28"),
        IPNetwork.Parse("2001:20::/28"),
        IPNetwork.Parse("2001:db8::/32"),
        IPNetwork.Parse("2002::/16"),
        IPNetwork.Parse("3fff::/20"),
    ];

    public static bool IsBlocked(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        // An IPv4-mapped address reaches the IPv4 host, so the IPv4 rules decide.
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => Array.Exists(BlockedV4, network => network.Contains(address)),
            AddressFamily.InterNetworkV6 => !GlobalUnicastV6.Contains(address)
                || Array.Exists(BlockedV6, network => network.Contains(address)),
            _ => true,
        };
    }
}
