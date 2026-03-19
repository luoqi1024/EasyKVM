using System.Windows;
using EasyKVM.Core.Diagnostics;
using EasyKVM.Core.Display;
using EasyKVM.Core.InputLeap;
using EasyKVM.Core.Networking;
using EasyKVM.Wpf.Services;
using EasyKVM.Wpf.ViewModels;

namespace EasyKVM.Wpf;

public partial class App : Application
{
    private GlobalHotKeyBindingService? _hotKeyBindingService;
    private EasyKvmRuntimeService? _runtimeService;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var logger = new ConsoleEasyKvmLogger();
        var ddcCiMonitorService = new DdcCiMonitorService(logger);
        var inputLeapProcessManager = new InputLeapProcessManager(logger);
        var udpLanDiscoveryService = new UdpLanDiscoveryService(
            logger,
            new UdpDiscoveryOptions(Environment.MachineName, NetworkRolePreference.Auto));

        _hotKeyBindingService = new GlobalHotKeyBindingService(logger);
        _runtimeService = new EasyKvmRuntimeService(
            logger,
            ddcCiMonitorService,
            inputLeapProcessManager,
            udpLanDiscoveryService);

        var mainWindowViewModel = new MainWindowViewModel(
            logger,
            ddcCiMonitorService,
            inputLeapProcessManager,
            udpLanDiscoveryService,
            _hotKeyBindingService,
            _runtimeService);

        var mainWindow = new MainWindow
        {
            DataContext = mainWindowViewModel
        };

        MainWindow = mainWindow;
        mainWindow.Show();

        await mainWindowViewModel.InitializeAsync();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (MainWindow?.DataContext is MainWindowViewModel mainWindowViewModel)
        {
            await mainWindowViewModel.DisposeAsync();
        }

        _hotKeyBindingService?.Dispose();

        if (_runtimeService is not null)
        {
            await _runtimeService.DisposeAsync();
        }

        base.OnExit(e);
    }
}
