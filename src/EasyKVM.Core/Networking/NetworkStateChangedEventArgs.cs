namespace EasyKVM.Core.Networking;

public sealed class NetworkStateChangedEventArgs : EventArgs
{
    public NetworkStateChangedEventArgs(NetworkStateSnapshot snapshot)
    {
        Snapshot = snapshot;
    }

    public NetworkStateSnapshot Snapshot { get; }
}
