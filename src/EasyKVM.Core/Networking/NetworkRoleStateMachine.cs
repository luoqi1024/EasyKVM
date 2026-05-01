using EasyKVM.Core.InputLeap;

namespace EasyKVM.Core.Networking;

public sealed class NetworkRoleStateMachine
{
    public NetworkStateSnapshot Evaluate(
        string localHostName,
        string localInstanceId,
        NetworkRolePreference preferredRole,
        InputLeapRole currentLocalRole,
        IEnumerable<DiscoveredPeer> discoveredPeers)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localHostName);
        ArgumentException.ThrowIfNullOrWhiteSpace(localInstanceId);
        ArgumentNullException.ThrowIfNull(discoveredPeers);

        var peers = discoveredPeers
            .OrderBy(peer => peer.HostName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(peer => peer.InstanceId, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var controller = ResolveController(localHostName, localInstanceId, preferredRole, currentLocalRole, peers);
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
        InputLeapRole currentLocalRole,
        IReadOnlyList<DiscoveredPeer> peers)
    {
        var local = new ElectionKey(localHostName, localInstanceId);
        if (peers.Count == 0)
        {
            return local;
        }

        var preferServerCandidates = new List<ElectionKey>();
        if (preferredRole == NetworkRolePreference.PreferServer)
        {
            preferServerCandidates.Add(local);
        }

        preferServerCandidates.AddRange(peers
            .Where(peer => peer.PreferredRole == NetworkRolePreference.PreferServer)
            .Select(peer => new ElectionKey(peer.HostName, peer.InstanceId)));

        if (preferServerCandidates.Count > 0)
        {
            return preferServerCandidates
                .OrderBy(key => key.SortKey, StringComparer.OrdinalIgnoreCase)
                .First();
        }

        var preferClientRequested =
            preferredRole == NetworkRolePreference.PreferClient ||
            peers.Any(peer => peer.PreferredRole == NetworkRolePreference.PreferClient);

        if (preferClientRequested)
        {
            var nonClientCandidates = EnumerateElectionKeys(localHostName, localInstanceId, peers)
                .Where(key => !IsPreferringClient(key, localInstanceId, preferredRole, peers))
                .OrderBy(key => key.SortKey, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (nonClientCandidates.Length > 0)
            {
                return nonClientCandidates[0];
            }
        }

        var advertisedServerCandidates = new List<ElectionKey>();
        if (currentLocalRole == InputLeapRole.Server)
        {
            advertisedServerCandidates.Add(local);
        }

        advertisedServerCandidates.AddRange(peers
            .Where(peer => peer.AdvertisedRole == InputLeapRole.Server)
            .Select(peer => new ElectionKey(peer.HostName, peer.InstanceId)));

        if (advertisedServerCandidates.Count > 0)
        {
            return advertisedServerCandidates
                .OrderBy(key => key.SortKey, StringComparer.OrdinalIgnoreCase)
                .First();
        }

        return EnumerateElectionKeys(localHostName, localInstanceId, peers)
            .OrderBy(key => key.SortKey, StringComparer.OrdinalIgnoreCase)
            .First();
    }

    private static bool IsPreferringClient(
        ElectionKey key,
        string localInstanceId,
        NetworkRolePreference preferredRole,
        IReadOnlyList<DiscoveredPeer> peers)
    {
        if (string.Equals(key.InstanceId, localInstanceId, StringComparison.OrdinalIgnoreCase))
        {
            return preferredRole == NetworkRolePreference.PreferClient;
        }

        var peer = peers.First(candidate =>
            string.Equals(candidate.InstanceId, key.InstanceId, StringComparison.OrdinalIgnoreCase));

        return peer.PreferredRole == NetworkRolePreference.PreferClient;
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
