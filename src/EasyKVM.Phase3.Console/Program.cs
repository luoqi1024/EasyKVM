using System.Text;
using EasyKVM.Core.Diagnostics;
using EasyKVM.Core.Networking;

Console.OutputEncoding = Encoding.UTF8;

return await RunAsync(args);

static async Task<int> RunAsync(string[] args)
{
    if (!Phase3Options.TryParse(args, out var options, out var parseError))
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
    var discoveryOptions = new UdpDiscoveryOptions(
        options.LocalHostName!,
        options.PreferredRole,
        options.Port,
        options.BroadcastIntervalMilliseconds,
        options.PeerTimeoutMilliseconds);

    try
    {
        await using var discoveryService = new UdpLanDiscoveryService(logger, discoveryOptions);
        discoveryService.StateChanged += (_, eventArgs) => PrintSnapshot(eventArgs.Snapshot);
        await discoveryService.StartAsync();

        Console.WriteLine("阶段 3 UDP 发现服务已启动。");
        Console.WriteLine($"本机名称：{options.LocalHostName}");
        Console.WriteLine($"角色偏好：{options.PreferredRole}");
        Console.WriteLine($"监听端口：{options.Port}");
        Console.WriteLine();

        if (options.ExitAfterSeconds is { } exitAfterSeconds)
        {
            Console.WriteLine($"将在 {exitAfterSeconds} 秒后自动退出当前阶段 3 测试。");
            await Task.Delay(TimeSpan.FromSeconds(exitAfterSeconds));
            return 0;
        }

        Console.WriteLine("按 Enter 退出当前阶段 3 测试。");
        await Task.Run(Console.ReadLine);
        return 0;
    }
    catch (Exception exception)
    {
        logger.Log(EasyKvmLogLevel.Error, "阶段 3 烟雾测试执行失败。", exception);
        return 1;
    }
}

static void PrintSnapshot(NetworkStateSnapshot snapshot)
{
    Console.WriteLine(
        $"[State] LocalRole={snapshot.LocalRole}, Controller={snapshot.ControllerHostName}, Counterpart={snapshot.CounterpartHostName ?? "N/A"}, Peers={snapshot.ActivePeers.Count}, UpdatedAt={snapshot.UpdatedAt:HH:mm:ss}");

    foreach (var peer in snapshot.ActivePeers)
    {
        Console.WriteLine(
            $"  Peer Host={peer.HostName}, IP={peer.IPAddress}, AdvertisedRole={peer.AdvertisedRole}, LastSeen={peer.LastSeenAt:HH:mm:ss}");
    }

    Console.WriteLine();
}

static void PrintUsage()
{
    Console.WriteLine("用法：");
    Console.WriteLine("  dotnet run --project .\\src\\EasyKVM.Phase3.Console -- --name PC-A");
    Console.WriteLine("  dotnet run --project .\\src\\EasyKVM.Phase3.Console -- --name PC-A --preferred-role Auto --exit-after 15");
    Console.WriteLine();
    Console.WriteLine("参数：");
    Console.WriteLine("  --name <host-name>               本机在阶段 3 状态机中的名称，默认当前机器名。");
    Console.WriteLine("  --preferred-role <Auto|Server|Client>  本机角色偏好。");
    Console.WriteLine("  --port <number>                  UDP 广播与监听端口，默认 45678。");
    Console.WriteLine("  --broadcast-interval <ms>        广播间隔，默认 2000。");
    Console.WriteLine("  --peer-timeout <ms>              对端过期时间，默认 6000。");
    Console.WriteLine("  --exit-after <seconds>           启动后自动等待指定秒数并退出。");
    Console.WriteLine("  --help                           显示帮助。");
}

internal sealed record Phase3Options(
    string? LocalHostName,
    NetworkRolePreference PreferredRole,
    int Port,
    int BroadcastIntervalMilliseconds,
    int PeerTimeoutMilliseconds,
    int? ExitAfterSeconds,
    bool ShowHelp)
{
    public static bool TryParse(string[] args, out Phase3Options options, out string? errorMessage)
    {
        string? localHostName = null;
        var preferredRole = NetworkRolePreference.Auto;
        var port = 45678;
        var broadcastIntervalMilliseconds = 2000;
        var peerTimeoutMilliseconds = 6000;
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

                case "--name":
                    if (!TryReadValue(args, ref index, out localHostName))
                    {
                        options = default!;
                        errorMessage = "参数 --name 缺少值。";
                        return false;
                    }

                    break;

                case "--preferred-role":
                    if (!TryReadValue(args, ref index, out var preferredRoleValue))
                    {
                        options = default!;
                        errorMessage = "参数 --preferred-role 缺少值。";
                        return false;
                    }

                    if (!TryParsePreferredRole(preferredRoleValue, out preferredRole))
                    {
                        options = default!;
                        errorMessage = "参数 --preferred-role 仅支持 Auto、Server、Client。";
                        return false;
                    }

                    break;

                case "--port":
                    if (!TryReadPositiveInt(args, ref index, out port))
                    {
                        options = default!;
                        errorMessage = "参数 --port 缺失或无效。";
                        return false;
                    }

                    break;

                case "--broadcast-interval":
                    if (!TryReadPositiveInt(args, ref index, out broadcastIntervalMilliseconds))
                    {
                        options = default!;
                        errorMessage = "参数 --broadcast-interval 缺失或无效。";
                        return false;
                    }

                    break;

                case "--peer-timeout":
                    if (!TryReadPositiveInt(args, ref index, out peerTimeoutMilliseconds))
                    {
                        options = default!;
                        errorMessage = "参数 --peer-timeout 缺失或无效。";
                        return false;
                    }

                    break;

                case "--exit-after":
                    if (!TryReadPositiveInt(args, ref index, out var parsedExitAfter))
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

        localHostName ??= Environment.MachineName;

        options = new Phase3Options(
            localHostName,
            preferredRole,
            port,
            broadcastIntervalMilliseconds,
            peerTimeoutMilliseconds,
            exitAfterSeconds,
            showHelp);

        errorMessage = null;
        return true;
    }

    private static bool TryParsePreferredRole(string value, out NetworkRolePreference preferredRole)
    {
        preferredRole = value.ToUpperInvariant() switch
        {
            "AUTO" => NetworkRolePreference.Auto,
            "SERVER" => NetworkRolePreference.PreferServer,
            "CLIENT" => NetworkRolePreference.PreferClient,
            _ => NetworkRolePreference.Auto
        };

        return value.Equals("Auto", StringComparison.OrdinalIgnoreCase) ||
               value.Equals("Server", StringComparison.OrdinalIgnoreCase) ||
               value.Equals("Client", StringComparison.OrdinalIgnoreCase);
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

    private static bool TryReadPositiveInt(string[] args, ref int index, out int value)
    {
        if (!TryReadValue(args, ref index, out var rawValue) ||
            !int.TryParse(rawValue, out value) ||
            value <= 0)
        {
            value = 0;
            return false;
        }

        return true;
    }
}
