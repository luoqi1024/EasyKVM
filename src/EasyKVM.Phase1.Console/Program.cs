using System.Text;
using EasyKVM.Core.Diagnostics;
using EasyKVM.Core.Display;

Console.OutputEncoding = Encoding.UTF8;

return RunPhase1SmokeTest(args);

static int RunPhase1SmokeTest(string[] args)
{
    if (!Phase1Options.TryParse(args, out var options, out var parseError))
    {
        Console.WriteLine(parseError);
        PrintUsage();
        return 1;
    }

    if (options.ShowHelp)
    {
        PrintUsage();
        return 0;
    }

    var logger = new ConsoleEasyKvmLogger();
    var service = new DdcCiMonitorService(logger);

    Console.WriteLine("=== EasyKVM Phase 1 / DDC-CI Smoke Test ===");
    Console.WriteLine();

    var monitors = service.GetPhysicalMonitors();
    if (monitors.Count == 0)
    {
        Console.WriteLine("没有枚举到可访问的物理显示器。请确认当前系统已连接支持 DDC/CI 的显示器，并以管理员权限运行。");
        return 1;
    }

    Console.WriteLine("已枚举到以下物理显示器：");
    foreach (var monitor in monitors)
    {
        Console.WriteLine(
            $"- MonitorIndex={monitor.MonitorIndex}, LogicalDisplay={monitor.LogicalDisplayIndex}, PhysicalMonitor={monitor.PhysicalMonitorIndex}, Description={monitor.Description}");
    }

    Console.WriteLine();
    Console.WriteLine("读取当前输入源：");

    foreach (var monitor in monitors)
    {
        if (service.TryReadInputSource(monitor.MonitorIndex, out var readResult, out var readError))
        {
            Console.WriteLine(FormatReadResult(readResult!));
        }
        else
        {
            Console.WriteLine($"- MonitorIndex={monitor.MonitorIndex}: 读取失败，{readError}");
        }
    }

    if (options.Action == Phase1Action.ListOnly)
    {
        Console.WriteLine();
        Console.WriteLine("当前仅执行读取。若要尝试发送切换命令，请使用：");
        Console.WriteLine("  dotnet run --project .\\src\\EasyKVM.Phase1.Console -- --monitor 0 --toggle");
        Console.WriteLine("  dotnet run --project .\\src\\EasyKVM.Phase1.Console -- --monitor 0 --set Hdmi2");
        return 0;
    }

    Console.WriteLine();
    Console.WriteLine($"准备向 MonitorIndex={options.MonitorIndex} 发送切换命令。");

    if (options.Action == Phase1Action.Toggle)
    {
        if (!service.TryToggleInputSource(options.MonitorIndex, out var currentState, out var nextSource, out var toggleError))
        {
            Console.WriteLine($"切换失败：{toggleError}");
            return 1;
        }

        Console.WriteLine(
            $"切换命令已发送。当前源={DescribeCurrentSource(currentState!)}, 目标源={nextSource.ToDisplayName()} (0x{(uint)nextSource:X2})。");

        return 0;
    }

    if (options.TargetSource is null)
    {
        Console.WriteLine("缺少目标输入源参数。");
        PrintUsage();
        return 1;
    }

    if (!service.TrySetInputSource(options.MonitorIndex, options.TargetSource.Value, out var setError))
    {
        Console.WriteLine($"切换失败：{setError}");
        return 1;
    }

    Console.WriteLine(
        $"切换命令已发送到 MonitorIndex={options.MonitorIndex}，目标输入源={options.TargetSource.Value.ToDisplayName()} (0x{(uint)options.TargetSource.Value:X2})。");

    return 0;
}

static string FormatReadResult(MonitorInputSourceReadResult result)
{
    return
        $"- MonitorIndex={result.Monitor.MonitorIndex}: Current={DescribeCurrentSource(result)}, Max=0x{result.RawMaximumValue:X2}, Description={result.Monitor.Description}";
}

static string DescribeCurrentSource(MonitorInputSourceReadResult result)
{
    return result.ParsedCurrentValue is { } inputSource
        ? $"{inputSource.ToDisplayName()} (0x{result.RawCurrentValue:X2})"
        : $"未知输入源 (0x{result.RawCurrentValue:X2})";
}

static void PrintUsage()
{
    Console.WriteLine("用法：");
    Console.WriteLine("  dotnet run --project .\\src\\EasyKVM.Phase1.Console");
    Console.WriteLine("  dotnet run --project .\\src\\EasyKVM.Phase1.Console -- --monitor 0 --toggle");
    Console.WriteLine("  dotnet run --project .\\src\\EasyKVM.Phase1.Console -- --monitor 0 --set Hdmi2");
    Console.WriteLine();
    Console.WriteLine("参数：");
    Console.WriteLine("  --monitor <index>    指定物理显示器编号，默认 0。");
    Console.WriteLine("  --toggle             读取当前输入源后，按内置规则切换到下一个输入源。");
    Console.WriteLine("  --set <source>       直接切换到指定输入源，例如 Hdmi1、Hdmi2、DisplayPort1。");
    Console.WriteLine("  --help               显示帮助。");
}

internal enum Phase1Action
{
    ListOnly,
    Toggle,
    Set
}

internal sealed record Phase1Options(int MonitorIndex, Phase1Action Action, MonitorInputSource? TargetSource, bool ShowHelp)
{
    public static bool TryParse(string[] args, out Phase1Options options, out string? errorMessage)
    {
        var monitorIndex = 0;
        var action = Phase1Action.ListOnly;
        MonitorInputSource? targetSource = null;
        var showHelp = false;

        for (var index = 0; index < args.Length; index++)
        {
            var arg = args[index];

            switch (arg)
            {
                case "--help":
                case "-h":
                    showHelp = true;
                    break;

                case "--monitor":
                    if (!TryReadValue(args, ref index, out var monitorValue))
                    {
                        options = default!;
                        errorMessage = "参数 --monitor 缺少值。";
                        return false;
                    }

                    if (!int.TryParse(monitorValue, out monitorIndex) || monitorIndex < 0)
                    {
                        options = default!;
                        errorMessage = "参数 --monitor 必须是大于等于 0 的整数。";
                        return false;
                    }

                    break;

                case "--toggle":
                    action = Phase1Action.Toggle;
                    targetSource = null;
                    break;

                case "--set":
                    if (!TryReadValue(args, ref index, out var sourceValue))
                    {
                        options = default!;
                        errorMessage = "参数 --set 缺少值。";
                        return false;
                    }

                    if (!Enum.TryParse(sourceValue, ignoreCase: true, out MonitorInputSource parsedSource))
                    {
                        options = default!;
                        errorMessage = $"无法识别输入源 \"{sourceValue}\"。";
                        return false;
                    }

                    action = Phase1Action.Set;
                    targetSource = parsedSource;
                    break;

                default:
                    options = default!;
                    errorMessage = $"未知参数：{arg}";
                    return false;
            }
        }

        options = new Phase1Options(monitorIndex, action, targetSource, showHelp);
        errorMessage = null;
        return true;
    }

    private static bool TryReadValue(string[] args, ref int index, out string value)
    {
        if (index + 1 >= args.Length)
        {
            value = string.Empty;
            return false;
        }

        value = args[index + 1];
        index++;
        return true;
    }
}
