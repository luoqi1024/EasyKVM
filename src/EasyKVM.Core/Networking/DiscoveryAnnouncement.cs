using EasyKVM.Core.InputLeap;

namespace EasyKVM.Core.Networking;

public sealed record DiscoveryAnnouncement(
    string HostName,
    string IP,
    InputLeapRole Role,
    NetworkRolePreference PreferredRole,
    string InstanceId);
