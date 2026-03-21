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

        var controller = ResolveController(localHostName, localInstanceId, preferredRole, peers);
        var localRole = string.Equals(controller.InstanceId, localInstanceId, StringComparison.OrdinalIgnoreCase)
            ? InputLeapRole.Server
            : InputLeapRole.Client;
        var controllerHostName = controller.HostName;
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

    private static ElectionKey ResolveController(
        string localHostName,
        string localInstanceId,
        NetworkRolePreference preferredRole,
        IReadOnlyList<DiscoveredPeer> peers)
    {
        var local = new ElectionKey(localHostName, localInstanceId);
        if (peers.Count == 0)
        {
            return local;
        }

        if (preferredRole == NetworkRolePreference.PreferServer)
        {
            return local;
        }

        var preferServerPeers = peers
            .Where(peer => peer.PreferredRole == NetworkRolePreference.PreferServer)
            .Select(peer => new ElectionKey(peer.HostName, peer.InstanceId))
            .ToArray();

        if (preferServerPeers.Length > 0)
        {
            return preferServerPeers
                .OrderBy(key => key.SortKey, StringComparer.OrdinalIgnoreCase)
                .First();
        }

        if (preferredRole == NetworkRolePreference.PreferClient)
        {
            return peers
                .Select(peer => new ElectionKey(peer.HostName, peer.InstanceId))
                .OrderBy(key => key.SortKey, StringComparer.OrdinalIgnoreCase)
                .First();
        }

        if (peers.Any(peer => peer.PreferredRole == NetworkRolePreference.PreferClient))
        {
            return local;
        }

        return EnumerateElectionKeys(localHostName, localInstanceId, peers)
            .OrderBy(key => key.SortKey, StringComparer.OrdinalIgnoreCase)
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
