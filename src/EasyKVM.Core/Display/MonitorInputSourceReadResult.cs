namespace EasyKVM.Core.Display;

public sealed record MonitorInputSourceReadResult(
    PhysicalMonitorDescriptor Monitor,
    uint RawCurrentValue,
    uint RawMaximumValue,
    MonitorInputSource? ParsedCurrentValue);
