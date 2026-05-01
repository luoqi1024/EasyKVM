using System.Net;
using System.Threading;
using EasyKVM.Core.Diagnostics;
using EasyKVM.Core.Display;
using EasyKVM.Core.InputLeap;
using EasyKVM.Core.Networking;

namespace EasyKVM.Wpf.Services;

public sealed class EasyKvmRuntimeService : IAsyncDisposable
{
    private readonly IEasyKvmLogger _logger;
    private readonly DdcCiMonitorService _ddcCiMonitorService;
    private readonly InputLeapProcessManager _inputLeapProcessManager;
    private readonly UdpLanDiscoveryService _udpLanDiscoveryService;
    private readonly SemaphoreSlim _roleTransitionGate = new(1, 1);
    private bool _hasCapturedLocalInputSource;
    private bool _started;
    private bool _disposed;
    private InputLeapScreenSide _screenConfiguration = InputLeapScreenSide.Right;

    public EasyKvmRuntimeService(
        IEasyKvmLogger logger,
        DdcCiMonitorService ddcCiMonitorService,
        InputLeapProcessManager inputLeapProcessManager,
        UdpLanDiscoveryService udpLanDiscoveryService)
    {
        _logger = logger;
        _ddcCiMonitorService = ddcCiMonitorService;
        _inputLeapProcessManager = inputLeapProcessManager;
        _udpLanDiscoveryService = udpLanDiscoveryService;
    }

    public event EventHandler<NetworkStateChangedEventArgs>? StateChanged;

    public IReadOnlyList<PhysicalMonitorDescriptor> Monitors { get; private set; } = Array.Empty<PhysicalMonitorDescriptor>();

    public int MonitorIndex { get; set; }

    public string LocalIpAddress { get; private set; } = IPAddress.Loopback.ToString();

    public MonitorInputSource LocalInputSource { get; private set; } = MonitorInputSource.Hdmi1;

    public MonitorInputSource PeerInputSource { get; set; } = MonitorInputSource.Hdmi2;

    public InputLeapScreenSide ScreenConfiguration
    {
        get => _screenConfiguration;
        set => _screenConfiguration = value;
    }

    public NetworkStateSnapshot? CurrentSnapshot => _udpLanDiscoveryService.CurrentSnapshot;

    public async Task StartAsync()
    {
        if (_started)
        {
            return;
        }

        Monitors = _ddcCiMonitorService.GetPhysicalMonitors();
        MonitorIndex = Monitors.FirstOrDefault()?.MonitorIndex ?? 0;
        LocalIpAddress = LocalNetworkEndpointResolver.ResolvePreferredIPv4AddressOrLoopback();
        RefreshLocalInputSource(forceCapture: true);

        _udpLanDiscoveryService.StateChanged += OnUdpStateChanged;
        await _udpLanDiscoveryService.StartAsync();
        _started = true;
    }

    public Task RefreshAsync()
    {
        Monitors = _ddcCiMonitorService.GetPhysicalMonitors();
        RefreshLocalInputSource(forceCapture: CurrentSnapshot?.LocalRole != InputLeapRole.Client);
        return Task.CompletedTask;
    }

    public async Task DeclareLocalControlAsync()
    {
        ThrowIfDisposed();

        var updateRoleTask = Task.Run(() => _udpLanDiscoveryService.UpdatePreferredRole(NetworkRolePreference.PreferServer));
        var displayTask = SwitchDisplayAsync(LocalInputSource);
        await Task.WhenAll(updateRoleTask, displayTask);
    }

    public async Task SwitchToPeerAsync()
    {
        ThrowIfDisposed();

        var snapshot = CurrentSnapshot;
        if (snapshot is null || snapshot.ActivePeers.Count == 0)
        {
            throw new InvalidOperationException("当前没有可用的局域网对端，无法切换到另一台电脑。");
        }

        var updateRoleTask = Task.Run(() => _udpLanDiscoveryService.UpdatePreferredRole(NetworkRolePreference.PreferClient));
        var displayTask = SwitchDisplayAsync(PeerInputSource);
        await Task.WhenAll(updateRoleTask, displayTask);
    }

    public async Task ToggleControlAsync()
    {
        var currentRole = CurrentSnapshot?.LocalRole ?? InputLeapRole.Server;

        if (currentRole == InputLeapRole.Server)
        {
            await SwitchToPeerAsync();
            return;
        }

        await DeclareLocalControlAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _udpLanDiscoveryService.StateChanged -= OnUdpStateChanged;
        await _udpLanDiscoveryService.DisposeAsync();
        _inputLeapProcessManager.Dispose();
        _roleTransitionGate.Dispose();
        _disposed = true;
    }

    private async void OnUdpStateChanged(object? sender, NetworkStateChangedEventArgs e)
    {
        StateChanged?.Invoke(this, e);
        NormalizePreferredRole(e.Snapshot);
        await EnsureInputLeapAlignmentAsync(e.Snapshot);
    }

    private async Task EnsureInputLeapAlignmentAsync(NetworkStateSnapshot snapshot)
    {
        await _roleTransitionGate.WaitAsync();

        try
        {
            if (snapshot.LocalRole == InputLeapRole.Server)
            {
                _inputLeapProcessManager.StopAll();
                _inputLeapProcessManager.StartServer(
                    new InputLeapServerLaunchOptions(
                        snapshot.LocalHostName,
                        snapshot.CounterpartHostName ?? "Peer",
                        _screenConfiguration,
                        LocalIpAddress));

                return;
            }

            var controllerPeer = snapshot.ActivePeers
                .FirstOrDefault(peer => string.Equals(peer.HostName, snapshot.ControllerHostName, StringComparison.OrdinalIgnoreCase));

            if (controllerPeer is null)
            {
                _inputLeapProcessManager.StopAll();
                return;
            }

            _inputLeapProcessManager.StopAll();
            _inputLeapProcessManager.StartClient(
                new InputLeapClientLaunchOptions(
                    snapshot.LocalHostName,
                    $"{controllerPeer.IPAddress}:24800"));
        }
        catch (Exception exception)
        {
            _logger.Log(EasyKvmLogLevel.Warning, "根据网络状态同步 Input Leap 主从角色失败。", exception);
        }
        finally
        {
            _roleTransitionGate.Release();
        }
    }

    private async Task SwitchDisplayAsync(MonitorInputSource targetSource)
    {
        await Task.Run(() =>
        {
            if (!_ddcCiMonitorService.TrySetInputSource(MonitorIndex, targetSource, out var errorMessage))
            {
                _logger.Log(EasyKvmLogLevel.Warning, $"DDC/CI 切换到 {targetSource.ToDisplayName()} 失败：{errorMessage}");
                return;
            }

            if (targetSource != PeerInputSource)
            {
                LocalInputSource = targetSource;
                _hasCapturedLocalInputSource = true;
            }
        });
    }

    private void RefreshLocalInputSource(bool forceCapture)
    {
        if (!_ddcCiMonitorService.TryReadInputSource(MonitorIndex, out var result, out _))
        {
            return;
        }

        if (result?.ParsedCurrentValue is { } currentSource &&
            (forceCapture || !_hasCapturedLocalInputSource))
        {
            LocalInputSource = currentSource;
            _hasCapturedLocalInputSource = true;
        }

        if (PeerInputSource == LocalInputSource)
        {
            PeerInputSource = PeerInputSource == MonitorInputSource.Hdmi1
                ? MonitorInputSource.DisplayPort1
                : MonitorInputSource.Hdmi1;
        }
    }

    private void NormalizePreferredRole(NetworkStateSnapshot snapshot)
    {
        var currentPreferredRole = _udpLanDiscoveryService.CurrentPreferredRole;
        if (currentPreferredRole == NetworkRolePreference.Auto)
        {
            return;
        }

        var controllerPeer = snapshot.ActivePeers
            .FirstOrDefault(peer => string.Equals(peer.HostName, snapshot.ControllerHostName, StringComparison.OrdinalIgnoreCase));

        var shouldResetToAuto =
            currentPreferredRole == NetworkRolePreference.PreferClient &&
            snapshot.LocalRole == InputLeapRole.Client &&
            controllerPeer?.AdvertisedRole == InputLeapRole.Server;

        // FIXED Bug 2: 仅当对方已切换为 Server 角色时，才将本机的 PreferServer 重置为 Auto
        // 原逻辑会在任何 Client 存在时就重置，导致 PreferServer 被立即覆盖
        // 改为需要对方的 AdvertisedRole 也是 Server，确保两端状态已同步
        shouldResetToAuto |=
            currentPreferredRole == NetworkRolePreference.PreferServer &&
            snapshot.LocalRole == InputLeapRole.Server &&
            controllerPeer?.AdvertisedRole == InputLeapRole.Server;

        if (shouldResetToAuto)
        {
            _udpLanDiscoveryService.UpdatePreferredRole(NetworkRolePreference.Auto);
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
