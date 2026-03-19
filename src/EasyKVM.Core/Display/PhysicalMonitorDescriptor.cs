namespace EasyKVM.Core.Display;

public sealed record PhysicalMonitorDescriptor(
    int MonitorIndex,
    int LogicalDisplayIndex,
    int PhysicalMonitorIndex,
    string Description);
