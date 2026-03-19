namespace EasyKVM.Core.Display;

public enum MonitorInputSource : uint
{
    Vga1 = 0x01,
    Vga2 = 0x02,
    Dvi1 = 0x03,
    Dvi2 = 0x04,
    Composite1 = 0x05,
    Composite2 = 0x06,
    SVideo1 = 0x07,
    SVideo2 = 0x08,
    Tuner1 = 0x09,
    Tuner2 = 0x0A,
    Tuner3 = 0x0B,
    Component1 = 0x0C,
    Component2 = 0x0D,
    Component3 = 0x0E,
    DisplayPort1 = 0x0F,
    DisplayPort2 = 0x10,
    Hdmi1 = 0x11,
    Hdmi2 = 0x12
}

public static class MonitorInputSourceExtensions
{
    public static bool TryFromRawValue(uint rawValue, out MonitorInputSource source)
    {
        if (Enum.IsDefined(typeof(MonitorInputSource), rawValue))
        {
            source = (MonitorInputSource)rawValue;
            return true;
        }

        source = default;
        return false;
    }

    public static string ToDisplayName(this MonitorInputSource source)
    {
        return source switch
        {
            MonitorInputSource.Vga1 => "VGA 1",
            MonitorInputSource.Vga2 => "VGA 2",
            MonitorInputSource.Dvi1 => "DVI 1",
            MonitorInputSource.Dvi2 => "DVI 2",
            MonitorInputSource.Composite1 => "Composite 1",
            MonitorInputSource.Composite2 => "Composite 2",
            MonitorInputSource.SVideo1 => "S-Video 1",
            MonitorInputSource.SVideo2 => "S-Video 2",
            MonitorInputSource.Tuner1 => "Tuner 1",
            MonitorInputSource.Tuner2 => "Tuner 2",
            MonitorInputSource.Tuner3 => "Tuner 3",
            MonitorInputSource.Component1 => "Component 1",
            MonitorInputSource.Component2 => "Component 2",
            MonitorInputSource.Component3 => "Component 3",
            MonitorInputSource.DisplayPort1 => "DisplayPort 1",
            MonitorInputSource.DisplayPort2 => "DisplayPort 2",
            MonitorInputSource.Hdmi1 => "HDMI 1",
            MonitorInputSource.Hdmi2 => "HDMI 2",
            _ => $"Unknown (0x{(uint)source:X2})"
        };
    }
}
