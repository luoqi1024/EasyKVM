using System.ComponentModel;
using EasyKVM.Core.Diagnostics;

namespace EasyKVM.Core.Display;

internal sealed class NativePhysicalMonitorSession : IDisposable
{
    private readonly IEasyKvmLogger _logger;
    private readonly List<NativeMethods.PhysicalMonitor[]> _physicalMonitorGroups;
    private bool _disposed;

    private NativePhysicalMonitorSession(
        IEasyKvmLogger logger,
        List<NativeMethods.PhysicalMonitor[]> physicalMonitorGroups,
        List<NativePhysicalMonitorEntry> monitors)
    {
        _logger = logger;
        _physicalMonitorGroups = physicalMonitorGroups;
        Monitors = monitors;
    }

    public IReadOnlyList<NativePhysicalMonitorEntry> Monitors { get; }

    public static NativePhysicalMonitorSession Create(IEasyKvmLogger logger)
    {
        var groups = new List<NativeMethods.PhysicalMonitor[]>();
        var monitors = new List<NativePhysicalMonitorEntry>();
        var logicalDisplayIndex = 1;

        NativeMethods.MonitorEnumProc callback = (hMonitor, _, _, _) =>
        {
            try
            {
                if (!NativeMethods.GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out var count))
                {
                    logger.Log(
                        EasyKvmLogLevel.Warning,
                        $"读取逻辑显示器 #{logicalDisplayIndex} 的物理显示器数量失败：{BuildWin32ErrorMessage("GetNumberOfPhysicalMonitorsFromHMONITOR")}");

                    logicalDisplayIndex++;
                    return true;
                }

                if (count == 0)
                {
                    logger.Log(
                        EasyKvmLogLevel.Warning,
                        $"逻辑显示器 #{logicalDisplayIndex} 没有暴露可访问的物理显示器句柄。");

                    logicalDisplayIndex++;
                    return true;
                }

                var physicalMonitors = new NativeMethods.PhysicalMonitor[checked((int)count)];
                if (!NativeMethods.GetPhysicalMonitorsFromHMONITOR(hMonitor, count, physicalMonitors))
                {
                    logger.Log(
                        EasyKvmLogLevel.Warning,
                        $"获取逻辑显示器 #{logicalDisplayIndex} 的物理显示器句柄失败：{BuildWin32ErrorMessage("GetPhysicalMonitorsFromHMONITOR")}");

                    logicalDisplayIndex++;
                    return true;
                }

                groups.Add(physicalMonitors);

                for (var physicalMonitorIndex = 0; physicalMonitorIndex < physicalMonitors.Length; physicalMonitorIndex++)
                {
                    var nativeMonitor = physicalMonitors[physicalMonitorIndex];
                    var description = string.IsNullOrWhiteSpace(nativeMonitor.Description)
                        ? "未命名显示器"
                        : nativeMonitor.Description.TrimEnd('\0', ' ');

                    monitors.Add(
                        new NativePhysicalMonitorEntry(
                            monitors.Count,
                            logicalDisplayIndex,
                            physicalMonitorIndex + 1,
                            description,
                            nativeMonitor.Handle));
                }
            }
            catch (Exception exception)
            {
                logger.Log(
                    EasyKvmLogLevel.Error,
                    $"枚举逻辑显示器 #{logicalDisplayIndex} 时出现未处理异常。",
                    exception);
            }

            logicalDisplayIndex++;
            return true;
        };

        if (!NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero))
        {
            throw new InvalidOperationException(BuildWin32ErrorMessage("EnumDisplayMonitors"));
        }

        return new NativePhysicalMonitorSession(logger, groups, monitors);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        foreach (var group in _physicalMonitorGroups)
        {
            if (group.Length == 0)
            {
                continue;
            }

            if (!NativeMethods.DestroyPhysicalMonitors((uint)group.Length, group))
            {
                _logger.Log(
                    EasyKvmLogLevel.Warning,
                    $"释放物理显示器句柄失败：{BuildWin32ErrorMessage("DestroyPhysicalMonitors")}");
            }
        }

        _disposed = true;
    }

    private static string BuildWin32ErrorMessage(string apiName)
    {
        var errorCode = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
        var errorMessage = new Win32Exception(errorCode).Message;
        return $"{apiName} 调用失败，Win32Error={errorCode}，Message={errorMessage}";
    }
}

internal sealed record NativePhysicalMonitorEntry(
    int MonitorIndex,
    int LogicalDisplayIndex,
    int PhysicalMonitorIndex,
    string Description,
    IntPtr Handle);
