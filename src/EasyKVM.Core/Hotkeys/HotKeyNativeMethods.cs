using System.Runtime.InteropServices;

namespace EasyKVM.Core.Hotkeys;

internal static class HotKeyNativeMethods
{
    internal const int WmHotKey = 0x0312;

    /// <summary>
    /// 向系统注册一个全局热键；注册成功后，窗口会收到 WM_HOTKEY 消息。
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RegisterHotKey(
        IntPtr hWnd,
        int id,
        uint fsModifiers,
        uint vk);

    /// <summary>
    /// 从系统注销已经注册的全局热键，避免宿主退出后热键占用残留。
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnregisterHotKey(
        IntPtr hWnd,
        int id);
}
