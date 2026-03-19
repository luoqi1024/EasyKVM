using System.Windows.Input;
using System.Windows.Interop;
using EasyKVM.Core.Diagnostics;
using EasyKVM.Core.Hotkeys;

namespace EasyKVM.Wpf.Services;

public sealed class GlobalHotKeyBindingService : IDisposable
{
    private readonly IEasyKvmLogger _logger;
    private GlobalHotKeyListener? _listener;
    private GlobalHotKeyRegistration? _currentRegistration;
    private bool _disposed;

    public GlobalHotKeyBindingService(IEasyKvmLogger logger)
    {
        _logger = logger;
    }

    public event EventHandler<GlobalHotKeyPressedEventArgs>? HotKeyPressed;

    public GlobalHotKeyRegistration? CurrentRegistration => _currentRegistration;

    public string CurrentDisplayText =>
        _currentRegistration is null
            ? "未设置"
            : $"{FormatModifiers(_currentRegistration.Modifiers)} + {KeyInterop.KeyFromVirtualKey((int)_currentRegistration.VirtualKey)}";

    public void Apply(GlobalHotKeyModifiers modifiers, Key key)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var registration = new GlobalHotKeyRegistration(
            0x455A,
            "UiSwitch",
            (uint)KeyInterop.VirtualKeyFromKey(key),
            modifiers | GlobalHotKeyModifiers.NoRepeat);

        var newListener = new GlobalHotKeyListener(_logger);
        newListener.HotKeyPressed += OnHotKeyPressed;

        try
        {
            newListener.Start(registration);
        }
        catch
        {
            newListener.HotKeyPressed -= OnHotKeyPressed;
            newListener.Dispose();
            throw;
        }

        var oldListener = _listener;
        _listener = newListener;
        _currentRegistration = registration;

        if (oldListener is not null)
        {
            oldListener.HotKeyPressed -= OnHotKeyPressed;
            oldListener.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_listener is not null)
        {
            _listener.HotKeyPressed -= OnHotKeyPressed;
            _listener.Dispose();
            _listener = null;
        }

        _disposed = true;
    }

    private void OnHotKeyPressed(object? sender, GlobalHotKeyPressedEventArgs e)
    {
        HotKeyPressed?.Invoke(this, e);
    }

    private static string FormatModifiers(GlobalHotKeyModifiers modifiers)
    {
        var tokens = new List<string>();

        if (modifiers.HasFlag(GlobalHotKeyModifiers.Control))
        {
            tokens.Add("Ctrl");
        }

        if (modifiers.HasFlag(GlobalHotKeyModifiers.Alt))
        {
            tokens.Add("Alt");
        }

        if (modifiers.HasFlag(GlobalHotKeyModifiers.Shift))
        {
            tokens.Add("Shift");
        }

        if (modifiers.HasFlag(GlobalHotKeyModifiers.Win))
        {
            tokens.Add("Win");
        }

        return string.Join(" + ", tokens);
    }
}
