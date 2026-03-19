namespace EasyKVM.Core.Hotkeys;

public sealed record GlobalHotKeyRegistration(
    int Id,
    string Name,
    uint VirtualKey,
    GlobalHotKeyModifiers Modifiers)
{
    public static GlobalHotKeyRegistration CreateDefaultSwitchHotKey()
    {
        return new GlobalHotKeyRegistration(
            Id: 0x455A,
            Name: "DefaultSwitch",
            VirtualKey: 0x51,
            Modifiers: GlobalHotKeyModifiers.Control | GlobalHotKeyModifiers.Alt | GlobalHotKeyModifiers.NoRepeat);
    }
}
