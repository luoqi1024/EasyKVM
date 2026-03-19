using System.Runtime.InteropServices;

namespace EasyKVM.Core.Display;

internal static class NativeMethods
{
    internal const byte InputSourceVcpCode = 0x60;
    internal const int PhysicalMonitorDescriptionSize = 128;

    internal delegate bool MonitorEnumProc(
        IntPtr hMonitor,
        IntPtr hdcMonitor,
        IntPtr lprcMonitor,
        IntPtr dwData);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct PhysicalMonitor
    {
        public IntPtr Handle;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = PhysicalMonitorDescriptionSize)]
        public string Description;
    }

    /// <summary>
    /// 枚举当前桌面上可见的逻辑显示器，并把每个 HMONITOR 句柄回调给托管代码。
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumDisplayMonitors(
        IntPtr hdc,
        IntPtr lprcClip,
        MonitorEnumProc lpfnEnum,
        IntPtr dwData);

    /// <summary>
    /// 根据逻辑显示器句柄获取其关联的物理显示器数量，用于后续申请 PHYSICAL_MONITOR 数组。
    /// </summary>
    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(
        IntPtr hMonitor,
        out uint numberOfPhysicalMonitors);

    /// <summary>
    /// 从逻辑显示器句柄取回实际的物理显示器句柄数组，后续所有 DDC/CI 调用都依赖这些句柄。
    /// </summary>
    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetPhysicalMonitorsFromHMONITOR(
        IntPtr hMonitor,
        uint physicalMonitorArraySize,
        [Out] PhysicalMonitor[] physicalMonitorArray);

    /// <summary>
    /// 向指定物理显示器写入 VCP 指令；这里会用于发送 0x60 输入源切换命令。
    /// </summary>
    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetVCPFeature(
        IntPtr hMonitor,
        byte bVCPCode,
        uint dwNewValue);

    /// <summary>
    /// 读取指定物理显示器的 VCP 指令当前值；阶段 1 用它读取输入源 0x60。
    /// </summary>
    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetVCPFeatureAndVCPFeatureReply(
        IntPtr hMonitor,
        byte bVCPCode,
        out uint pvct,
        out uint pdwCurrentValue,
        out uint pdwMaximumValue);

    /// <summary>
    /// 释放 GetPhysicalMonitorsFromHMONITOR 返回的物理显示器句柄，避免句柄泄漏。
    /// </summary>
    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DestroyPhysicalMonitors(
        uint physicalMonitorArraySize,
        [In] PhysicalMonitor[] physicalMonitorArray);
}
