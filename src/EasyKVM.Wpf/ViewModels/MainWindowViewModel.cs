using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EasyKVM.Core.Diagnostics;
using EasyKVM.Core.Display;
using EasyKVM.Core.Hotkeys;
using EasyKVM.Core.InputLeap;
using EasyKVM.Core.Networking;
using EasyKVM.Wpf.Models;
using EasyKVM.Wpf.Services;

namespace EasyKVM.Wpf.ViewModels;

public partial class MainWindowViewModel : ObservableObject, IAsyncDisposable
{
    private readonly IEasyKvmLogger _logger;
    private readonly DdcCiMonitorService _ddcCiMonitorService;
    private readonly InputLeapProcessManager _inputLeapProcessManager;
    private readonly UdpLanDiscoveryService _udpLanDiscoveryService;
    private readonly GlobalHotKeyBindingService _hotKeyBindingService;
    private readonly EasyKvmRuntimeService _runtimeService;

    public MainWindowViewModel(
        IEasyKvmLogger logger,
        DdcCiMonitorService ddcCiMonitorService,
        InputLeapProcessManager inputLeapProcessManager,
        UdpLanDiscoveryService udpLanDiscoveryService,
        GlobalHotKeyBindingService hotKeyBindingService,
        EasyKvmRuntimeService runtimeService)
    {
        _logger = logger;
        _ddcCiMonitorService = ddcCiMonitorService;
        _inputLeapProcessManager = inputLeapProcessManager;
        _udpLanDiscoveryService = udpLanDiscoveryService;
        _hotKeyBindingService = hotKeyBindingService;
        _runtimeService = runtimeService;

        AvailableInputSources = new ObservableCollection<InputSourceOption>(
            Enum.GetValues<MonitorInputSource>()
                .Select(source => new InputSourceOption(source, source.ToDisplayName())));

        HotKeyModifierOptions = new ObservableCollection<HotKeyModifierOption>(
            new[]
            {
                new HotKeyModifierOption("Ctrl + Alt", GlobalHotKeyModifiers.Control | GlobalHotKeyModifiers.Alt),
                new HotKeyModifierOption("Ctrl + Shift", GlobalHotKeyModifiers.Control | GlobalHotKeyModifiers.Shift),
                new HotKeyModifierOption("Alt + Shift", GlobalHotKeyModifiers.Alt | GlobalHotKeyModifiers.Shift),
                new HotKeyModifierOption("Ctrl + Alt + Shift", GlobalHotKeyModifiers.Control | GlobalHotKeyModifiers.Alt | GlobalHotKeyModifiers.Shift)
            });

        HotKeyKeyOptions = new ObservableCollection<HotKeyKeyOption>(
            Enumerable.Range((int)Key.A, 26)
                .Select(value => (Key)value)
                .Concat(new[] { Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.F7, Key.F8, Key.F9, Key.F10, Key.F11, Key.F12 })
                .Select(key => new HotKeyKeyOption(key, key.ToString())));

        AvailableScreenSides = new ObservableCollection<ScreenSideOption>(
            new[]
            {
                new ScreenSideOption(InputLeapScreenSide.Left, "左侧"),
                new ScreenSideOption(InputLeapScreenSide.Right, "右侧"),
                new ScreenSideOption(InputLeapScreenSide.Up, "上方"),
                new ScreenSideOption(InputLeapScreenSide.Down, "下方")
            });

        SelectedInputSource = AvailableInputSources.FirstOrDefault(option => option.Value == MonitorInputSource.Hdmi2);
        SelectedHotKeyModifier = HotKeyModifierOptions.First();
        SelectedHotKeyKey = HotKeyKeyOptions.First(option => option.Key == Key.Q);
        SelectedScreenSide = AvailableScreenSides.First(option => option.Value == InputLeapScreenSide.Right);

        _runtimeService.StateChanged += OnRuntimeStateChanged;
        _hotKeyBindingService.HotKeyPressed += OnHotKeyPressed;
    }

    public ObservableCollection<InputSourceOption> AvailableInputSources { get; }

    public ObservableCollection<HotKeyModifierOption> HotKeyModifierOptions { get; }

    public ObservableCollection<HotKeyKeyOption> HotKeyKeyOptions { get; }

    public ObservableCollection<ScreenSideOption> AvailableScreenSides { get; }

    [ObservableProperty]
    private string _windowTitle = "EasyKVM 控制台";

    [ObservableProperty]
    private string _localHostName = Environment.MachineName;

    [ObservableProperty]
    private string _localIpAddress = "0.0.0.0";

    [ObservableProperty]
    private string _pairingStatus = "等待配对...";

    [ObservableProperty]
    private string _currentRole = "主控端";

    [ObservableProperty]
    private string _connectedPeer = "未发现对端";

    [ObservableProperty]
    private string _monitorStatus = "正在读取显示器状态...";

    [ObservableProperty]
    private string _hotKeySummary = "Ctrl + Alt + Q";

    [ObservableProperty]
    private string _lastActionStatus = "等待用户操作";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private InputSourceOption? _selectedInputSource;

    partial void OnSelectedInputSourceChanged(InputSourceOption? value)
    {
        if (value is not null)
        {
            _runtimeService.PeerInputSource = value.Value;
        }
    }

    [ObservableProperty]
    private ScreenSideOption? _selectedScreenSide;

    partial void OnSelectedScreenSideChanged(ScreenSideOption? value)
    {
        if (value is not null)
        {
            _runtimeService.ScreenConfiguration = value.Value;
        }
    }

    [ObservableProperty]
    private HotKeyModifierOption? _selectedHotKeyModifier;

    [ObservableProperty]
    private HotKeyKeyOption? _selectedHotKeyKey;

    public async Task InitializeAsync()
    {
        await _runtimeService.StartAsync();
        await _runtimeService.RefreshAsync();

        LocalHostName = Environment.MachineName;
        LocalIpAddress = _runtimeService.LocalIpAddress;
        MonitorStatus = BuildMonitorStatus();

        if (SelectedInputSource is not null)
        {
            _runtimeService.PeerInputSource = SelectedInputSource.Value;
        }

        if (SelectedScreenSide is not null)
        {
            _runtimeService.ScreenConfiguration = SelectedScreenSide.Value;
        }

        ApplyHotKeySetting();
        UpdateFromSnapshot(_udpLanDiscoveryService.CurrentSnapshot);
        LastActionStatus = "系统已就绪";
    }

    [RelayCommand]
    private async Task DeclareKeyboardHereAsync()
    {
        await ExecuteActionAsync(
            "已将本机声明为主控端",
            async () => await _runtimeService.DeclareLocalControlAsync());
    }

    [RelayCommand]
    private async Task SwitchToPeerAsync()
    {
        await ExecuteActionAsync(
            "已完成切换",
            async () => await _runtimeService.ToggleControlAsync());
    }

    [RelayCommand]
    private async Task RefreshStatusAsync()
    {
        await ExecuteActionAsync(
            "已刷新显示器与网络状态",
            async () =>
            {
                await _runtimeService.RefreshAsync();
                LocalIpAddress = _runtimeService.LocalIpAddress;
                MonitorStatus = BuildMonitorStatus();
                UpdateFromSnapshot(_runtimeService.CurrentSnapshot);
            });
    }

    [RelayCommand]
    private Task ApplyHotKeySettingAsync()
    {
        ApplyHotKeySetting();
        LastActionStatus = $"已应用快捷键：{HotKeySummary}";
        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _runtimeService.StateChanged -= OnRuntimeStateChanged;
        _hotKeyBindingService.HotKeyPressed -= OnHotKeyPressed;
        GC.SuppressFinalize(this);
        await Task.CompletedTask;
    }

    private async Task ExecuteActionAsync(string successMessage, Func<Task> action)
    {
        if (IsBusy)
        {
            return;
        }

        try
        {
            IsBusy = true;
            await action();
            MonitorStatus = BuildMonitorStatus();
            LastActionStatus = successMessage;
        }
        catch (Exception exception)
        {
            _logger.Log(EasyKvmLogLevel.Warning, "UI 操作执行失败。", exception);
            LastActionStatus = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OnRuntimeStateChanged(object? sender, NetworkStateChangedEventArgs e)
    {
        _ = Application.Current.Dispatcher.InvokeAsync(() =>
        {
            UpdateFromSnapshot(e.Snapshot);
        });
    }

    private void OnHotKeyPressed(object? sender, GlobalHotKeyPressedEventArgs e)
    {
        _ = Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            await ExecuteActionAsync(
                "已通过全局热键完成切换",
                async () => await _runtimeService.ToggleControlAsync());
        });
    }

    private void UpdateFromSnapshot(NetworkStateSnapshot? snapshot)
    {
        if (snapshot is null)
        {
            PairingStatus = "等待配对...";
            ConnectedPeer = "未发现对端";
            CurrentRole = "主控端";
            return;
        }

        CurrentRole = snapshot.LocalRole == InputLeapRole.Server ? "主控端" : "被控端";
        PairingStatus = snapshot.ActivePeers.Count == 0
            ? "等待配对..."
            : $"已连接到：{snapshot.CounterpartHostName ?? snapshot.ControllerHostName}";

        ConnectedPeer = snapshot.CounterpartHostName ?? "未发现对端";
    }

    private void ApplyHotKeySetting()
    {
        if (SelectedHotKeyModifier is null || SelectedHotKeyKey is null)
        {
            return;
        }

        _hotKeyBindingService.Apply(SelectedHotKeyModifier.Modifiers, SelectedHotKeyKey.Key);
        HotKeySummary = _hotKeyBindingService.CurrentDisplayText;
    }

    private string BuildMonitorStatus()
    {
        var monitors = _runtimeService.Monitors;
        if (monitors.Count == 0)
        {
            return "未枚举到可访问的物理显示器。";
        }

        var monitor = monitors.FirstOrDefault(item => item.MonitorIndex == _runtimeService.MonitorIndex) ?? monitors[0];
        var peerSource = SelectedInputSource?.DisplayName ?? _runtimeService.PeerInputSource.ToDisplayName();
        return $"{monitor.Description} | 本机输入源：{_runtimeService.LocalInputSource.ToDisplayName()} | 对端输入源：{peerSource}";
    }
}
