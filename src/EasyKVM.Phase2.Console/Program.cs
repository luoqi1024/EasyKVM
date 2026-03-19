using System.Text;
using EasyKVM.Core.Diagnostics;
using EasyKVM.Core.Hotkeys;
using EasyKVM.Core.InputLeap;

Console.OutputEncoding = Encoding.UTF8;

return await RunAsync(args);

static async Task<int> RunAsync(string[] args)
{
    if (!Phase2Options.TryParse(args, out var options, out var parseError))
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

    try
    {
        using var processManager = new InputLeapProcessManager(logger, options.InputLeapRoot);
        using var hotKeyListener = options.EnableHotKey ? new GlobalHotKeyListener(logger) : null;

        if (hotKeyListener is not null)
        {
            hotKeyListener.HotKeyPressed += (_, eventArgs) =>
            {
                Console.WriteLine($"[HotKey] {eventArgs.Timestamp:HH:mm:ss} 捕获到 {eventArgs.Registration.Name}。");
            };

            hotKeyListener.Start(GlobalHotKeyRegistration.CreateDefaultSwitchHotKey());
            Console.WriteLine("全局热键监听已启动：Ctrl+Alt+Q");
            Console.WriteLine();
        }

        switch (options.Mode)
        {
            case Phase2Mode.HotKey:
                Console.WriteLine("当前仅测试全局热键监听。");
                break;

            case Phase2Mode.Server:
                {
                    var session = processManager.StartServer(
                        new InputLeapServerLaunchOptions(
                            options.LocalName!,
                            options.PeerName!,
                            options.PeerSide!.Value,
                            options.ListenAddress,
                            options.LocalHostAlias,
                            options.PeerHostAlias));

                    PrintSession(session);
                    break;
                }

            case Phase2Mode.Client:
                {
                    var session = processManager.StartClient(
                        new InputLeapClientLaunchOptions(
                            options.LocalName!,
                            options.ServerAddress!));

                    PrintSession(session);
                    break;
                }

            default:
                throw new ArgumentOutOfRangeException();
        }

        Console.WriteLine();
        if (options.ExitAfterSeconds is { } exitAfterSeconds)
        {
            Console.WriteLine($"将在 {exitAfterSeconds} 秒后自动退出当前阶段 2 测试。");
            await Task.Delay(TimeSpan.FromSeconds(exitAfterSeconds));
            return 0;
        }

        Console.WriteLine("按 Enter 退出当前阶段 2 测试。");

        var cancellation = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        ConsoleCancelEventHandler? cancelHandler = null;
        cancelHandler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.TrySetResult(0);
        };

        Console.CancelKeyPress += cancelHandler;

        try
        {
            var readLineTask = Task.Run(Console.ReadLine);
            await Task.WhenAny(readLineTask, cancellation.Task);
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }

        return 0;
    }
    catch (Exception exception)
    {
        logger.Log(EasyKvmLogLevel.Error, "阶段 2 烟雾测试执行失败。", exception);
        return 1;
    }
}

static void PrintSession(InputLeapManagedSession session)
{
    Console.WriteLine($"角色：{session.Role}");
    Console.WriteLine($"PID：{session.ProcessId}");
    Console.WriteLine($"可执行文件：{session.ExecutablePath}");
    Console.WriteLine($"工作目录：{session.WorkingDirectory}");
    Console.WriteLine($"日志文件：{session.LogPath}");

    if (!string.IsNullOrWhiteSpace(session.ConfigurationPath))
    {
        Console.WriteLine($"配置文件：{session.ConfigurationPath}");
    }
}

static void PrintUsage()
{
    Console.WriteLine("用法：");
    Console.WriteLine("  dotnet run --project .\\src\\EasyKVM.Phase2.Console -- --mode hotkey");
    Console.WriteLine("  dotnet run --project .\\src\\EasyKVM.Phase2.Console -- --mode server --local-name PC-A --peer-name PC-B --peer-side Right");
    Console.WriteLine("  dotnet run --project .\\src\\EasyKVM.Phase2.Console -- --mode client --local-name PC-B --server-address 192.168.1.10");
    Console.WriteLine();
    Console.WriteLine("参数：");
    Console.WriteLine("  --mode <hotkey|server|client>    选择阶段 2 的测试模式。");
    Console.WriteLine("  --listen-hotkey                  注册 Ctrl+Alt+Q，全局打印热键触发日志。");
    Console.WriteLine("  --local-name <name>              当前机器在 Input Leap 中的屏幕名。");
    Console.WriteLine("  --peer-name <name>               对端机器的屏幕名，仅 server 模式需要。");
    Console.WriteLine("  --peer-side <Left|Right|Up|Down> 对端位于当前机器的哪个方向，仅 server 模式需要。");
    Console.WriteLine("  --server-address <host[:port]>   Input Leap Server 地址，仅 client 模式需要。");
    Console.WriteLine("  --listen-address <address>       指定 server 监听地址，例如 :24800。");
    Console.WriteLine("  --input-leap-root <path>         显式指定 Input Leap 安装目录。");
    Console.WriteLine("  --local-host-alias <hostname>    生成 server 配置时，为当前屏幕名增加主机别名。");
    Console.WriteLine("  --peer-host-alias <hostname>     生成 server 配置时，为对端屏幕名增加主机别名。");
    Console.WriteLine("  --exit-after <seconds>           启动后自动等待指定秒数并退出，便于无交互测试。");
    Console.WriteLine("  --help                           显示帮助。");
}

internal enum Phase2Mode
{
    HotKey,
    Server,
    Client
}

internal sealed record Phase2Options(
    Phase2Mode Mode,
    bool EnableHotKey,
    string? LocalName,
    string? PeerName,
    InputLeapScreenSide? PeerSide,
    string? ServerAddress,
    string? ListenAddress,
    string? InputLeapRoot,
    string? LocalHostAlias,
    string? PeerHostAlias,
    int? ExitAfterSeconds,
    bool ShowHelp)
{
    public static bool TryParse(string[] args, out Phase2Options options, out string? errorMessage)
    {
        var mode = Phase2Mode.HotKey;
        var enableHotKey = false;
        string? localName = null;
        string? peerName = null;
        InputLeapScreenSide? peerSide = null;
        string? serverAddress = null;
        string? listenAddress = null;
        string? inputLeapRoot = null;
        string? localHostAlias = null;
        string? peerHostAlias = null;
        int? exitAfterSeconds = null;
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

                case "--mode":
                    if (!TryReadValue(args, ref index, out var modeValue) ||
                        !Enum.TryParse(modeValue, ignoreCase: true, out mode))
                    {
                        options = default!;
                        errorMessage = "参数 --mode 缺失或无效。";
                        return false;
                    }

                    break;

                case "--listen-hotkey":
                    enableHotKey = true;
                    break;

                case "--local-name":
                    if (!TryReadValue(args, ref index, out localName))
                    {
                        options = default!;
                        errorMessage = "参数 --local-name 缺少值。";
                        return false;
                    }

                    break;

                case "--peer-name":
                    if (!TryReadValue(args, ref index, out peerName))
                    {
                        options = default!;
                        errorMessage = "参数 --peer-name 缺少值。";
                        return false;
                    }

                    break;

                case "--peer-side":
                    if (!TryReadValue(args, ref index, out var sideValue) ||
                        !Enum.TryParse(sideValue, ignoreCase: true, out InputLeapScreenSide parsedSide))
                    {
                        options = default!;
                        errorMessage = "参数 --peer-side 缺失或无效。";
                        return false;
                    }

                    peerSide = parsedSide;
                    break;

                case "--server-address":
                    if (!TryReadValue(args, ref index, out serverAddress))
                    {
                        options = default!;
                        errorMessage = "参数 --server-address 缺少值。";
                        return false;
                    }

                    break;

                case "--listen-address":
                    if (!TryReadValue(args, ref index, out listenAddress))
                    {
                        options = default!;
                        errorMessage = "参数 --listen-address 缺少值。";
                        return false;
                    }

                    break;

                case "--input-leap-root":
                    if (!TryReadValue(args, ref index, out inputLeapRoot))
                    {
                        options = default!;
                        errorMessage = "参数 --input-leap-root 缺少值。";
                        return false;
                    }

                    break;

                case "--local-host-alias":
                    if (!TryReadValue(args, ref index, out localHostAlias))
                    {
                        options = default!;
                        errorMessage = "参数 --local-host-alias 缺少值。";
                        return false;
                    }

                    break;

                case "--peer-host-alias":
                    if (!TryReadValue(args, ref index, out peerHostAlias))
                    {
                        options = default!;
                        errorMessage = "参数 --peer-host-alias 缺少值。";
                        return false;
                    }

                    break;

                case "--exit-after":
                    if (!TryReadValue(args, ref index, out var exitAfterValue) ||
                        !int.TryParse(exitAfterValue, out var parsedExitAfter) ||
                        parsedExitAfter < 0)
                    {
                        options = default!;
                        errorMessage = "参数 --exit-after 缺失或无效。";
                        return false;
                    }

                    exitAfterSeconds = parsedExitAfter;
                    break;

                default:
                    options = default!;
                    errorMessage = $"未知参数：{arg}";
                    return false;
            }
        }

        localName ??= Environment.MachineName;
        enableHotKey |= mode == Phase2Mode.HotKey;

        if (!Validate(mode, localName, peerName, peerSide, serverAddress, out errorMessage))
        {
            options = default!;
            return false;
        }

        options = new Phase2Options(
            mode,
            enableHotKey,
            localName,
            peerName,
            peerSide,
            serverAddress,
            listenAddress,
            inputLeapRoot,
            localHostAlias,
            peerHostAlias,
            exitAfterSeconds,
            showHelp);

        return true;
    }

    private static bool Validate(
        Phase2Mode mode,
        string? localName,
        string? peerName,
        InputLeapScreenSide? peerSide,
        string? serverAddress,
        out string? errorMessage)
    {
        if (mode == Phase2Mode.Server)
        {
            if (string.IsNullOrWhiteSpace(localName))
            {
                errorMessage = "server 模式要求提供 --local-name。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(peerName))
            {
                errorMessage = "server 模式要求提供 --peer-name。";
                return false;
            }

            if (peerSide is null)
            {
                errorMessage = "server 模式要求提供 --peer-side。";
                return false;
            }
        }

        if (mode == Phase2Mode.Client)
        {
            if (string.IsNullOrWhiteSpace(localName))
            {
                errorMessage = "client 模式要求提供 --local-name。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(serverAddress))
            {
                errorMessage = "client 模式要求提供 --server-address。";
                return false;
            }
        }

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
