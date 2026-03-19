using EasyKVM.Core.InputLeap;

namespace EasyKVM.Core.Networking;

public sealed class NetworkRoleStateMachine
{
    public NetworkStateSnapshot Evaluate(
        string localHostName,
        string localInstanceId,
        NetworkRolePreference preferredRole,
        IEnumerable<DiscoveredPeer> discoveredPeers)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localHostName);
        ArgumentException.ThrowIfNullOrWhiteSpace(localInstanceId);
        ArgumentNullException.ThrowIfNull(discoveredPeers);

        var peers = discoveredPeers
            .OrderBy(peer => peer.HostName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(peer => peer.InstanceId, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var localRole = ResolveLocalRole(localHostName, localInstanceId, preferredRole, peers);
        var controllerHostName = ResolveControllerHostName(localHostName, localInstanceId, preferredRole, peers);
        var counterpartHostName = peers.FirstOrDefault()?.HostName;

        return new NetworkStateSnapshot(
            localHostName,
            localInstanceId,
            preferredRole,
            localRole,
            controllerHostName,
            counterpartHostName,
            peers,
            DateTimeOffset.Now);
    }

    private static InputLeapRole ResolveLocalRole(
        string localHostName,
        string localInstanceId,
        NetworkRolePreference preferredRole,
        IReadOnlyList<DiscoveredPeer> peers)
    {
        if (peers.Count == 0)
        {
            return preferredRole switch
            {
                NetworkRolePreference.PreferClient => InputLeapRole.Client,
                _ => InputLeapRole.Server
            };
        }

        if (preferredRole == NetworkRolePreference.PreferServer)
        {
            return InputLeapRole.Server;
        }

        if (preferredRole == NetworkRolePreference.PreferClient)
        {
            return InputLeapRole.Client;
        }

        var electedController = EnumerateElectionKeys(localHostName, localInstanceId, peers)
            .OrderBy(key => key.SortKey, StringComparer.OrdinalIgnoreCase)
            .First();

        return string.Equals(electedController.InstanceId, localInstanceId, StringComparison.OrdinalIgnoreCase)
            ? InputLeapRole.Server
            : InputLeapRole.Client;
    }

    private static string ResolveControllerHostName(
        string localHostName,
        string localInstanceId,
        NetworkRolePreference preferredRole,
        IReadOnlyList<DiscoveredPeer> peers)
    {
        if (preferredRole == NetworkRolePreference.PreferServer || peers.Count == 0)
        {
            return preferredRole == NetworkRolePreference.PreferClient && peers.Count > 0
                ? peers[0].HostName
                : localHostName;
        }

        if (preferredRole == NetworkRolePreference.PreferClient)
        {
            return peers[0].HostName;
        }

        return EnumerateElectionKeys(localHostName, localInstanceId, peers)
            .OrderBy(key => key.SortKey, StringComparer.OrdinalIgnoreCase)
            .Select(key => key.HostName)
            .First();
    }

    private static IEnumerable<ElectionKey> EnumerateElectionKeys(
        string localHostName,
        string localInstanceId,
        IEnumerable<DiscoveredPeer> peers)
    {
        yield return new ElectionKey(localHostName, localInstanceId);

        foreach (var peer in peers)
        {
            yield return new ElectionKey(peer.HostName, peer.InstanceId);
        }
    }

    private sealed record ElectionKey(string HostName, string InstanceId)
    {
        public string SortKey => $"{HostName}|{InstanceId}";
    }
}
