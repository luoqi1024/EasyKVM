using EasyKVM.Core.InputLeap;

namespace EasyKVM.Core.Networking;

public sealed record NetworkStateSnapshot(
    string LocalHostName,
    string LocalInstanceId,
    NetworkRolePreference PreferredRole,
    InputLeapRole LocalRole,
    string ControllerHostName,
    string? CounterpartHostName,
    IReadOnlyList<DiscoveredPeer> ActivePeers,
    DateTimeOffset UpdatedAt);
