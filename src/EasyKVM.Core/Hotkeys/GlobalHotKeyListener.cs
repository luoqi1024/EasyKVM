using System.ComponentModel;
using System.Windows.Interop;
using System.Windows.Threading;
using EasyKVM.Core.Diagnostics;

namespace EasyKVM.Core.Hotkeys;

public sealed class GlobalHotKeyListener : IDisposable
{
    private readonly IEasyKvmLogger _logger;
    private readonly object _syncRoot = new();
    private Thread? _messageLoopThread;
    private Dispatcher? _dispatcher;
    private HwndSource? _hwndSource;
    private GlobalHotKeyRegistration? _registration;
    private bool _disposed;

    public GlobalHotKeyListener(IEasyKvmLogger logger)
    {
        _logger = logger;
    }

    public event EventHandler<GlobalHotKeyPressedEventArgs>? HotKeyPressed;

    public GlobalHotKeyRegistration? CurrentRegistration
    {
        get
        {
            lock (_syncRoot)
            {
                return _registration;
            }
        }
    }

    public void Start(GlobalHotKeyRegistration registration)
    {
        ArgumentNullException.ThrowIfNull(registration);
        ThrowIfDisposed();
        Thread messageLoopThread;
        Exception? startupException = null;
        using var startupSignal = new ManualResetEventSlim(false);

        lock (_syncRoot)
        {
            if (_messageLoopThread is not null)
            {
                throw new InvalidOperationException("全局热键监听已经启动，不能重复启动。");
            }

            _registration = registration;
            messageLoopThread = new Thread(() =>
            {
                try
                {
                    var dispatcher = Dispatcher.CurrentDispatcher;

                    var parameters = new HwndSourceParameters("EasyKVM.GlobalHotKeySink")
                    {
                        Width = 0,
                        Height = 0,
                        PositionX = 0,
                        PositionY = 0,
                        WindowStyle = 0
                    };

                    var hwndSource = new HwndSource(parameters);
                    hwndSource.AddHook(WndProc);

                    if (!HotKeyNativeMethods.RegisterHotKey(
                            hwndSource.Handle,
                            registration.Id,
                            (uint)registration.Modifiers,
                            registration.VirtualKey))
                    {
                        var errorCode = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                        throw new Win32Exception(errorCode, $"RegisterHotKey 调用失败，Win32Error={errorCode}");
                    }

                    lock (_syncRoot)
                    {
                        _dispatcher = dispatcher;
                        _hwndSource = hwndSource;
                    }

                    _logger.Log(
                        EasyKvmLogLevel.Info,
                        $"全局热键监听已启动：Name={registration.Name}, Modifiers={registration.Modifiers}, VirtualKey=0x{registration.VirtualKey:X2}。");
                }
                catch (Exception exception)
                {
                    startupException = exception;
                }
                finally
                {
                    startupSignal.Set();
                }

                if (startupException is null)
                {
                    Dispatcher.Run();
                }

                CleanupWindowResources();
            });

            messageLoopThread.Name = "EasyKVM.GlobalHotKeyListener";
            messageLoopThread.IsBackground = true;
            messageLoopThread.SetApartmentState(ApartmentState.STA);
            _messageLoopThread = messageLoopThread;
        }

        messageLoopThread.Start();
        startupSignal.Wait();

        if (startupException is not null)
        {
            lock (_syncRoot)
            {
                _messageLoopThread = null;
                _dispatcher = null;
                _hwndSource = null;
                _registration = null;
            }

            throw new InvalidOperationException("启动全局热键监听失败。", startupException);
        }
    }

    public void Dispose()
    {
        Dispatcher? dispatcher;
        Thread? messageLoopThread;

        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            dispatcher = _dispatcher;
            messageLoopThread = _messageLoopThread;
        }

        if (dispatcher is not null)
        {
            if (!dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
            {
                dispatcher.Invoke(CleanupWindowResources);
            }

            dispatcher.InvokeShutdown();
        }

        if (messageLoopThread is not null && messageLoopThread.IsAlive)
        {
            messageLoopThread.Join(TimeSpan.FromSeconds(3));
        }

        lock (_syncRoot)
        {
            _messageLoopThread = null;
            _dispatcher = null;
            _hwndSource = null;
            _registration = null;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != HotKeyNativeMethods.WmHotKey)
        {
            return IntPtr.Zero;
        }

        GlobalHotKeyRegistration? registration;
        lock (_syncRoot)
        {
            registration = _registration;
        }

        if (registration is null || wParam.ToInt32() != registration.Id)
        {
            return IntPtr.Zero;
        }

        handled = true;

        _logger.Log(
            EasyKvmLogLevel.Info,
            $"捕获到全局热键：Name={registration.Name}, Modifiers={registration.Modifiers}, VirtualKey=0x{registration.VirtualKey:X2}。");

        HotKeyPressed?.Invoke(this, new GlobalHotKeyPressedEventArgs(registration, DateTimeOffset.Now));
        return IntPtr.Zero;
    }

    private void CleanupWindowResources()
    {
        GlobalHotKeyRegistration? registration;
        HwndSource? hwndSource;

        lock (_syncRoot)
        {
            registration = _registration;
            hwndSource = _hwndSource;
        }

        if (registration is not null && hwndSource is not null)
        {
            if (!HotKeyNativeMethods.UnregisterHotKey(hwndSource.Handle, registration.Id))
            {
                var errorCode = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                if (errorCode != 1419)
                {
                    _logger.Log(
                        EasyKvmLogLevel.Warning,
                        $"UnregisterHotKey 调用失败，Win32Error={errorCode}。");
                }
            }
        }

        if (hwndSource is not null)
        {
            hwndSource.RemoveHook(WndProc);
            hwndSource.Dispose();
        }

        lock (_syncRoot)
        {
            _hwndSource = null;
            _dispatcher = null;
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
