using EasyKVM.Core.InputLeap;

namespace EasyKVM.Core.Networking;

public sealed record DiscoveredPeer(
    string HostName,
    string IPAddress,
    string InstanceId,
    InputLeapRole AdvertisedRole,
    NetworkRolePreference PreferredRole,
    DateTimeOffset LastSeenAt);
