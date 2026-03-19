using System.ComponentModel;
using EasyKVM.Core.Diagnostics;

namespace EasyKVM.Core.Display;

public sealed class DdcCiMonitorService
{
    private readonly IEasyKvmLogger _logger;

    public DdcCiMonitorService(IEasyKvmLogger logger)
    {
        _logger = logger;
    }

    public IReadOnlyList<PhysicalMonitorDescriptor> GetPhysicalMonitors()
    {
        try
        {
            using var session = NativePhysicalMonitorSession.Create(_logger);
            return session.Monitors
                .Select(ToDescriptor)
                .ToArray();
        }
        catch (Exception exception)
        {
            _logger.Log(EasyKvmLogLevel.Error, "枚举显示器失败。", exception);
            return Array.Empty<PhysicalMonitorDescriptor>();
        }
    }

    public bool TryReadInputSource(int monitorIndex, out MonitorInputSourceReadResult? result, out string? errorMessage)
    {
        result = null;
        errorMessage = null;

        try
        {
            using var session = NativePhysicalMonitorSession.Create(_logger);
            if (!TryGetMonitor(session, monitorIndex, out var nativeMonitor, out errorMessage))
            {
                return false;
            }

            if (!NativeMethods.GetVCPFeatureAndVCPFeatureReply(
                    nativeMonitor.Handle,
                    NativeMethods.InputSourceVcpCode,
                    out _,
                    out var currentValue,
                    out var maximumValue))
            {
                errorMessage = BuildWin32ErrorMessage("GetVCPFeatureAndVCPFeatureReply");
                _logger.Log(EasyKvmLogLevel.Warning, $"读取显示器 #{monitorIndex} 输入源失败：{errorMessage}");
                return false;
            }

            result = new MonitorInputSourceReadResult(
                ToDescriptor(nativeMonitor),
                currentValue,
                maximumValue,
                MonitorInputSourceExtensions.TryFromRawValue(currentValue, out var parsedInputSource)
                    ? parsedInputSource
                    : null);

            return true;
        }
        catch (Exception exception)
        {
            errorMessage = $"读取显示器 #{monitorIndex} 输入源时发生异常：{exception.Message}";
            _logger.Log(EasyKvmLogLevel.Error, errorMessage, exception);
            return false;
        }
    }

    public bool TrySetInputSource(int monitorIndex, MonitorInputSource targetSource, out string? errorMessage)
    {
        errorMessage = null;

        try
        {
            using var session = NativePhysicalMonitorSession.Create(_logger);
            if (!TryGetMonitor(session, monitorIndex, out var nativeMonitor, out errorMessage))
            {
                return false;
            }

            if (!NativeMethods.SetVCPFeature(
                    nativeMonitor.Handle,
                    NativeMethods.InputSourceVcpCode,
                    (uint)targetSource))
            {
                errorMessage = BuildWin32ErrorMessage("SetVCPFeature");
                _logger.Log(
                    EasyKvmLogLevel.Warning,
                    $"向显示器 #{monitorIndex} 发送输入源切换命令失败：{errorMessage}");

                return false;
            }

            _logger.Log(
                EasyKvmLogLevel.Info,
                $"已向显示器 #{monitorIndex} 发送输入源切换命令：{targetSource.ToDisplayName()} (0x{(uint)targetSource:X2})。");

            return true;
        }
        catch (Exception exception)
        {
            errorMessage = $"切换显示器 #{monitorIndex} 输入源时发生异常：{exception.Message}";
            _logger.Log(EasyKvmLogLevel.Error, errorMessage, exception);
            return false;
        }
    }

    public bool TryToggleInputSource(
        int monitorIndex,
        out MonitorInputSourceReadResult? currentState,
        out MonitorInputSource nextSource,
        out string? errorMessage)
    {
        currentState = null;
        nextSource = MonitorInputSource.Hdmi1;
        errorMessage = null;

        if (!TryReadInputSource(monitorIndex, out currentState, out errorMessage))
        {
            return false;
        }

        nextSource = SelectNextSource(currentState!.RawCurrentValue);
        return TrySetInputSource(monitorIndex, nextSource, out errorMessage);
    }

    private static bool TryGetMonitor(
        NativePhysicalMonitorSession session,
        int monitorIndex,
        out NativePhysicalMonitorEntry nativeMonitor,
        out string? errorMessage)
    {
        var matchedMonitor = session.Monitors.FirstOrDefault(monitor => monitor.MonitorIndex == monitorIndex);

        if (matchedMonitor is null)
        {
            nativeMonitor = null!;
            errorMessage = $"找不到编号为 {monitorIndex} 的物理显示器。";
            return false;
        }

        nativeMonitor = matchedMonitor;
        errorMessage = null;
        return true;
    }

    private static PhysicalMonitorDescriptor ToDescriptor(NativePhysicalMonitorEntry nativeMonitor)
    {
        return new PhysicalMonitorDescriptor(
            nativeMonitor.MonitorIndex,
            nativeMonitor.LogicalDisplayIndex,
            nativeMonitor.PhysicalMonitorIndex,
            nativeMonitor.Description);
    }

    private static MonitorInputSource SelectNextSource(uint rawCurrentValue)
    {
        if (MonitorInputSourceExtensions.TryFromRawValue(rawCurrentValue, out var currentSource))
        {
            return currentSource switch
            {
                MonitorInputSource.Hdmi1 => MonitorInputSource.Hdmi2,
                MonitorInputSource.Hdmi2 => MonitorInputSource.Hdmi1,
                MonitorInputSource.DisplayPort1 => MonitorInputSource.Hdmi1,
                MonitorInputSource.DisplayPort2 => MonitorInputSource.Hdmi1,
                MonitorInputSource.Dvi1 => MonitorInputSource.Hdmi1,
                MonitorInputSource.Dvi2 => MonitorInputSource.Hdmi1,
                _ => MonitorInputSource.Hdmi1
            };
        }

        return MonitorInputSource.Hdmi1;
    }

    private static string BuildWin32ErrorMessage(string apiName)
    {
        var errorCode = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
        var errorMessage = new Win32Exception(errorCode).Message;
        return $"{apiName} 调用失败，Win32Error={errorCode}，Message={errorMessage}";
    }
}
