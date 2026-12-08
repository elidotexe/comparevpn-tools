using System.Net;
using System.Net.Sockets;

namespace CompareVPN.Web;

/// <summary>
/// This class decides who counts as "the same visitor" for the lookup limit.
///
/// In plain terms, here is what happens:
///   1. An IPv4 address written in IPv6 form ("::ffff:1.1.1.1") is treated as the plain IPv4 address.
///   2. An IPv4 address counts on its own.
///   3. An IPv6 address counts as its whole /64 block (its first four groups). A home IPv6 connection is usually given
///      a whole /64 block and can switch between its addresses at will, so counting single addresses would let one
///      visitor make unlimited lookups.
///   The result is only used in memory to count lookups in the current minute; it is never logged or stored.
/// </summary>
internal static class LookupLimitKey
{
    // How many leading bytes of an IPv6 address make up its /64 block.
    private const int BlockBytes = 8;

    /// <summary>
    /// Returns the text that names the visitor for the lookup limit: the IPv4 address, or the IPv6 address's /64
    /// block (e.g. <c>2001:db8:1:2::/64</c>). An unknown address gives an empty text, so all of those share one count.
    /// </summary>
    public static string For(IPAddress? address)
    {
        if (address is null)
        {
            return string.Empty;
        }

        // Step 1: "::ffff:1.1.1.1" is the IPv4 address 1.1.1.1.
        var tidied = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

        // Step 2 and 3: IPv4 on its own, IPv6 by its /64 block.
        return tidied.AddressFamily == AddressFamily.InterNetworkV6 ? BlockOf(tidied) : tidied.ToString();
    }

    /// <summary>Keeps the first 64 bits of an IPv6 address and sets the rest to zero.</summary>
    private static string BlockOf(IPAddress address)
    {
        Span<byte> bytes = stackalloc byte[16];
        address.TryWriteBytes(bytes, out _);
        bytes[BlockBytes..].Clear();
        return $"{new IPAddress(bytes)}/64";
    }
}
