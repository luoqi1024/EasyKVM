namespace EasyKVM.Core.Hotkeys;

public sealed class GlobalHotKeyPressedEventArgs : EventArgs
{
    public GlobalHotKeyPressedEventArgs(GlobalHotKeyRegistration registration, DateTimeOffset timestamp)
    {
        Registration = registration;
        Timestamp = timestamp;
    }

    public GlobalHotKeyRegistration Registration { get; }

    public DateTimeOffset Timestamp { get; }
}
