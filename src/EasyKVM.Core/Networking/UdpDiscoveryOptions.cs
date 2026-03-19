namespace EasyKVM.Core.Networking;

public sealed record UdpDiscoveryOptions(
    string LocalHostName,
    NetworkRolePreference PreferredRole = NetworkRolePreference.Auto,
    int Port = 45678,
    int BroadcastIntervalMilliseconds = 2000,
    int PeerTimeoutMilliseconds = 6000)
{
    public TimeSpan BroadcastInterval => TimeSpan.FromMilliseconds(BroadcastIntervalMilliseconds);

    public TimeSpan PeerTimeout => TimeSpan.FromMilliseconds(PeerTimeoutMilliseconds);
}
