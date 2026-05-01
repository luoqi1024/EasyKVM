using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using EasyKVM.Core.Diagnostics;
using EasyKVM.Core.InputLeap;

namespace EasyKVM.Core.Networking;

public sealed class UdpLanDiscoveryService : IAsyncDisposable, IDisposable
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IEasyKvmLogger _logger;
    private readonly UdpDiscoveryOptions _options;
    private readonly NetworkRoleStateMachine _stateMachine;
    private readonly Dictionary<string, DiscoveredPeer> _peers = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _syncRoot = new();
    private readonly string _localInstanceId;
    private NetworkRolePreference _preferredRole;

    private CancellationTokenSource? _cts;
    private Task? _listenTask;
    private Task? _broadcastTask;
    private Task? _cleanupTask;
    private UdpClient? _listener;
    private UdpClient? _sender;
    private LocalNetworkEndpoint? _localEndpoint;
    private bool _disposed;
    private NetworkStateSnapshot? _currentSnapshot;

    public UdpLanDiscoveryService(IEasyKvmLogger logger, UdpDiscoveryOptions options)
    {
        _logger = logger;
        _options = options;
        _stateMachine = new NetworkRoleStateMachine();
        _localInstanceId = Guid.NewGuid().ToString("N");
        _preferredRole = options.PreferredRole;
    }

    public event EventHandler<NetworkStateChangedEventArgs>? StateChanged;

    public NetworkStateSnapshot? CurrentSnapshot
    {
        get
        {
            lock (_syncRoot)
            {
                return _currentSnapshot;
            }
        }
    }

    public NetworkRolePreference CurrentPreferredRole
    {
        get
        {
            lock (_syncRoot)
            {
                return _preferredRole;
            }
        }
    }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        lock (_syncRoot)
        {
            ThrowIfDisposed();

            if (_cts is not null)
            {
                throw new InvalidOperationException("UDP 发现服务已经启动。");
            }

            _localEndpoint = LocalNetworkEndpointResolver.ResolvePreferredIPv4Endpoint();
            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _listener = CreateListener(_options.Port);
            _sender = CreateSender(_localEndpoint);
            _currentSnapshot = _stateMachine.Evaluate(
                _options.LocalHostName,
                _localInstanceId,
                _preferredRole,
                InputLeapRole.Server,
                Array.Empty<DiscoveredPeer>());

            _listenTask = Task.Run(() => ListenLoopAsync(_cts.Token), _cts.Token);
            _broadcastTask = Task.Run(() => BroadcastLoopAsync(_cts.Token), _cts.Token);
            _cleanupTask = Task.Run(() => CleanupLoopAsync(_cts.Token), _cts.Token);
        }

        PublishCurrentState();
        LogSelectedLocalEndpoint();
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        CancellationTokenSource? cts;
        Task? listenTask;
        Task? broadcastTask;
        Task? cleanupTask;
        UdpClient? listener;
        UdpClient? sender;

        lock (_syncRoot)
        {
            cts = _cts;
            listenTask = _listenTask;
            broadcastTask = _broadcastTask;
            cleanupTask = _cleanupTask;
            listener = _listener;
            sender = _sender;

            _cts = null;
            _listenTask = null;
            _broadcastTask = null;
            _cleanupTask = null;
            _listener = null;
            _sender = null;
            _localEndpoint = null;
        }

        if (cts is null)
        {
            return;
        }

        cts.Cancel();
        listener?.Dispose();
        sender?.Dispose();

        var tasks = new[] { listenTask, broadcastTask, cleanupTask }
            .Where(task => task is not null)
            .Cast<Task>()
            .ToArray();

        try
        {
            await Task.WhenAll(tasks);
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        finally
        {
            cts.Dispose();
        }
    }

    public void UpdatePreferredRole(NetworkRolePreference preferredRole)
    {
        lock (_syncRoot)
        {
            ThrowIfDisposed();

            if (_preferredRole == preferredRole)
            {
                return;
            }

            _preferredRole = preferredRole;
        }

        RecomputeState();
        RequestImmediateBroadcast();
    }

    public void Dispose()
    {
        DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        await StopAsync();
        _disposed = true;
    }

    private async Task ListenLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                UdpReceiveResult receiveResult;

                try
                {
                    receiveResult = await _listener!.ReceiveAsync(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (SocketException exception) when (exception.SocketErrorCode is SocketError.Interrupted or SocketError.OperationAborted)
                {
                    break;
                }

                var announcement = TryDeserializeAnnouncement(receiveResult.Buffer);
                if (announcement is null)
                {
                    continue;
                }

                if (string.Equals(announcement.InstanceId, _localInstanceId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var resolvedIpAddress = string.IsNullOrWhiteSpace(announcement.IP)
                    ? receiveResult.RemoteEndPoint.Address.ToString()
                    : announcement.IP;

                lock (_syncRoot)
                {
                    _peers[announcement.InstanceId] = new DiscoveredPeer(
                        announcement.HostName,
                        resolvedIpAddress,
                        announcement.InstanceId,
                        announcement.Role,
                        announcement.PreferredRole,
                        DateTimeOffset.Now);
                }

                RecomputeState();
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.Log(EasyKvmLogLevel.Error, "UDP 监听后台服务异常退出。", exception);
        }
    }

    private async Task BroadcastLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                DiscoveryAnnouncement announcement;

                lock (_syncRoot)
                {
                    var snapshot = _currentSnapshot!;
                    announcement = new DiscoveryAnnouncement(
                        _options.LocalHostName,
                        _localEndpoint?.LocalAddress.ToString() ?? IPAddress.Loopback.ToString(),
                        snapshot.LocalRole,
                        _preferredRole,
                        _localInstanceId);
                }

                var payload = JsonSerializer.SerializeToUtf8Bytes(announcement, SerializerOptions);
                await SendBroadcastAsync(payload, cancellationToken);
                await Task.Delay(_options.BroadcastInterval, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        catch (Exception exception)
        {
            _logger.Log(EasyKvmLogLevel.Error, "UDP 广播后台服务异常退出。", exception);
        }
    }

    private async Task CleanupLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);

                var changed = false;
                lock (_syncRoot)
                {
                    var now = DateTimeOffset.Now;
                    var expiredPeerIds = _peers
                        .Where(pair => now - pair.Value.LastSeenAt > _options.PeerTimeout)
                        .Select(pair => pair.Key)
                        .ToArray();

                    foreach (var expiredPeerId in expiredPeerIds)
                    {
                        changed |= _peers.Remove(expiredPeerId);
                    }
                }

                if (changed)
                {
                    RecomputeState();
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void RecomputeState()
    {
        NetworkStateSnapshot snapshot;
        var shouldPublish = false;

        lock (_syncRoot)
        {
            snapshot = _stateMachine.Evaluate(
                _options.LocalHostName,
                _localInstanceId,
                _preferredRole,
                _currentSnapshot?.LocalRole ?? InputLeapRole.Server,
                _peers.Values);

            if (_currentSnapshot is null || HasMeaningfulDifference(_currentSnapshot, snapshot))
            {
                _currentSnapshot = snapshot;
                shouldPublish = true;
            }
        }

        if (shouldPublish)
        {
            PublishCurrentState();
        }
    }

    private void PublishCurrentState()
    {
        NetworkStateSnapshot snapshot;

        lock (_syncRoot)
        {
            snapshot = _currentSnapshot!;
        }

        _logger.Log(
            EasyKvmLogLevel.Info,
            $"网络状态更新：LocalRole={snapshot.LocalRole}, Controller={snapshot.ControllerHostName}, Counterpart={snapshot.CounterpartHostName ?? "N/A"}, Peers={snapshot.ActivePeers.Count}。");

        StateChanged?.Invoke(this, new NetworkStateChangedEventArgs(snapshot));
    }

    private static UdpClient CreateListener(int port)
    {
        var listener = new UdpClient(AddressFamily.InterNetwork);
        listener.EnableBroadcast = true;
        listener.Client.ExclusiveAddressUse = false;
        listener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        listener.Client.Bind(new IPEndPoint(IPAddress.Any, port));
        return listener;
    }

    private async Task SendBroadcastAsync(byte[] payload, CancellationToken cancellationToken)
    {
        var sender = _sender!;
        var endpoints = BuildBroadcastEndpoints(_localEndpoint);

        foreach (var endpoint in endpoints
                     .DistinctBy(endpoint => endpoint.Address.ToString(), StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await sender.SendAsync(payload, endpoint);
        }
    }

    private void RequestImmediateBroadcast()
    {
        UdpClient? sender;
        LocalNetworkEndpoint? localEndpoint;
        DiscoveryAnnouncement? announcement;

        lock (_syncRoot)
        {
            sender = _sender;
            localEndpoint = _localEndpoint;

            if (sender is null || _currentSnapshot is null)
            {
                return;
            }

            announcement = new DiscoveryAnnouncement(
                _options.LocalHostName,
                localEndpoint?.LocalAddress.ToString() ?? IPAddress.Loopback.ToString(),
                _currentSnapshot.LocalRole,
                _preferredRole,
                _localInstanceId);
        }

        var payload = JsonSerializer.SerializeToUtf8Bytes(announcement, SerializerOptions);
        var endpoints = BuildBroadcastEndpoints(localEndpoint);

        _ = Task.Run(async () =>
        {
            try
            {
                foreach (var endpoint in endpoints
                             .DistinctBy(item => item.Address.ToString(), StringComparer.OrdinalIgnoreCase))
                {
                    await sender.SendAsync(payload, endpoint);
                }
            }
            catch (ObjectDisposedException)
            {
            }
            catch (SocketException exception) when (exception.SocketErrorCode is SocketError.Interrupted or SocketError.OperationAborted)
            {
            }
            catch (Exception exception)
            {
                _logger.Log(EasyKvmLogLevel.Warning, "立即发送 UDP 状态广播失败。", exception);
            }
        });
    }

    private IReadOnlyList<IPEndPoint> BuildBroadcastEndpoints(LocalNetworkEndpoint? localEndpoint)
    {
        var endpoints = new List<IPEndPoint>
        {
            new(IPAddress.Broadcast, _options.Port)
        };

        if (localEndpoint is not null &&
            !IPAddress.Broadcast.Equals(localEndpoint.BroadcastAddress))
        {
            endpoints.Add(new IPEndPoint(localEndpoint.BroadcastAddress, _options.Port));
        }

        return endpoints;
    }

    private void LogSelectedLocalEndpoint()
    {
        if (_localEndpoint is null)
        {
            _logger.Log(
                EasyKvmLogLevel.Warning,
                "未找到可用的真实 IPv4 网卡，UDP 发现将回退到系统默认路由。");
            return;
        }

        _logger.Log(
            EasyKvmLogLevel.Info,
            $"UDP 发现绑定网卡：{_localEndpoint.InterfaceName}, IP={_localEndpoint.LocalAddress}, Broadcast={_localEndpoint.BroadcastAddress}, Gateway={_localEndpoint.GatewayAddress?.ToString() ?? "N/A"}。");
    }

    private static UdpClient CreateSender(LocalNetworkEndpoint? localEndpoint)
    {
        var sender = new UdpClient(AddressFamily.InterNetwork)
        {
            EnableBroadcast = true
        };

        if (localEndpoint is not null)
        {
            sender.Client.Bind(new IPEndPoint(localEndpoint.LocalAddress, 0));
        }

        return sender;
    }

    private static DiscoveryAnnouncement? TryDeserializeAnnouncement(byte[] buffer)
    {
        try
        {
            return JsonSerializer.Deserialize<DiscoveryAnnouncement>(buffer, SerializerOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool HasMeaningfulDifference(NetworkStateSnapshot previous, NetworkStateSnapshot current)
    {
        if (previous.LocalRole != current.LocalRole ||
            !string.Equals(previous.ControllerHostName, current.ControllerHostName, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(previous.CounterpartHostName, current.CounterpartHostName, StringComparison.OrdinalIgnoreCase) ||
            previous.ActivePeers.Count != current.ActivePeers.Count)
        {
            return true;
        }

        for (var index = 0; index < previous.ActivePeers.Count; index++)
        {
            var oldPeer = previous.ActivePeers[index];
            var newPeer = current.ActivePeers[index];

            if (!string.Equals(oldPeer.HostName, newPeer.HostName, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(oldPeer.IPAddress, newPeer.IPAddress, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(oldPeer.InstanceId, newPeer.InstanceId, StringComparison.OrdinalIgnoreCase) ||
                oldPeer.AdvertisedRole != newPeer.AdvertisedRole ||
                oldPeer.PreferredRole != newPeer.PreferredRole)
            {
                return true;
            }
        }

        return false;
    }
    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
