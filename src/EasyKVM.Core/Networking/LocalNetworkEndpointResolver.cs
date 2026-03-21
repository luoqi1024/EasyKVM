using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace EasyKVM.Core.Networking;

public sealed record LocalNetworkEndpoint(
    string InterfaceName,
    NetworkInterfaceType InterfaceType,
    IPAddress LocalAddress,
    IPAddress SubnetMask,
    IPAddress BroadcastAddress,
    IPAddress? GatewayAddress);

public static class LocalNetworkEndpointResolver
{
    public static LocalNetworkEndpoint? ResolvePreferredIPv4Endpoint()
    {
        var candidates = new List<(int Score, LocalNetworkEndpoint Endpoint)>();

        foreach (var networkInterface in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (networkInterface.OperationalStatus != OperationalStatus.Up ||
                networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            var ipProperties = networkInterface.GetIPProperties();
            var gatewayAddress = ipProperties.GatewayAddresses
                .Select(gateway => gateway.Address)
                .FirstOrDefault(address =>
                    address.AddressFamily == AddressFamily.InterNetwork &&
                    !IPAddress.Any.Equals(address) &&
                    !IPAddress.None.Equals(address));

            foreach (var unicastAddress in ipProperties.UnicastAddresses)
            {
                if (unicastAddress.Address.AddressFamily != AddressFamily.InterNetwork ||
                    unicastAddress.IPv4Mask is null ||
                    IsApipaAddress(unicastAddress.Address))
                {
                    continue;
                }

                var endpoint = new LocalNetworkEndpoint(
                    networkInterface.Name,
                    networkInterface.NetworkInterfaceType,
                    unicastAddress.Address,
                    unicastAddress.IPv4Mask,
                    CalculateBroadcastAddress(unicastAddress.Address, unicastAddress.IPv4Mask),
                    gatewayAddress);

                candidates.Add((ScoreEndpoint(networkInterface, endpoint), endpoint));
            }
        }

        return candidates
            .OrderByDescending(candidate => candidate.Score)
            .ThenBy(candidate => candidate.Endpoint.InterfaceName, StringComparer.OrdinalIgnoreCase)
            .Select(candidate => candidate.Endpoint)
            .FirstOrDefault();
    }

    public static string ResolvePreferredIPv4AddressOrLoopback()
    {
        return ResolvePreferredIPv4Endpoint()?.LocalAddress.ToString() ?? IPAddress.Loopback.ToString();
    }

    private static int ScoreEndpoint(NetworkInterface networkInterface, LocalNetworkEndpoint endpoint)
    {
        var score = 0;

        if (endpoint.GatewayAddress is not null)
        {
            score += 1000;
        }

        if (IsPrivateAddress(endpoint.LocalAddress))
        {
            score += 200;
        }

        score += networkInterface.NetworkInterfaceType switch
        {
            NetworkInterfaceType.Ethernet => 50,
            NetworkInterfaceType.GigabitEthernet => 50,
            NetworkInterfaceType.Wireless80211 => 45,
            NetworkInterfaceType.FastEthernetFx => 40,
            NetworkInterfaceType.FastEthernetT => 40,
            _ => 0
        };

        if (LooksVirtual(networkInterface))
        {
            score -= 150;
        }

        return score;
    }

    private static bool LooksVirtual(NetworkInterface networkInterface)
    {
        var combinedText = $"{networkInterface.Name} {networkInterface.Description}";

        return combinedText.Contains("virtual", StringComparison.OrdinalIgnoreCase) ||
               combinedText.Contains("vmware", StringComparison.OrdinalIgnoreCase) ||
               combinedText.Contains("hyper-v", StringComparison.OrdinalIgnoreCase) ||
               combinedText.Contains("vethernet", StringComparison.OrdinalIgnoreCase) ||
               combinedText.Contains("docker", StringComparison.OrdinalIgnoreCase) ||
               combinedText.Contains("tailscale", StringComparison.OrdinalIgnoreCase) ||
               combinedText.Contains("zerotier", StringComparison.OrdinalIgnoreCase) ||
               combinedText.Contains("wireguard", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsApipaAddress(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes.Length == 4 && bytes[0] == 169 && bytes[1] == 254;
    }

    private static bool IsPrivateAddress(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        if (bytes.Length != 4)
        {
            return false;
        }

        return bytes[0] == 10 ||
               (bytes[0] == 192 && bytes[1] == 168) ||
               (bytes[0] == 172 && bytes[1] is >= 16 and <= 31);
    }

    private static IPAddress CalculateBroadcastAddress(IPAddress address, IPAddress subnetMask)
    {
        var addressBytes = address.GetAddressBytes();
        var maskBytes = subnetMask.GetAddressBytes();
        var broadcastBytes = new byte[addressBytes.Length];

        for (var index = 0; index < addressBytes.Length; index++)
        {
            broadcastBytes[index] = (byte)(addressBytes[index] | ~maskBytes[index]);
        }

        return new IPAddress(broadcastBytes);
    }
}
