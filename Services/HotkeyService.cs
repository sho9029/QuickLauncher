using System.Runtime.InteropServices;

namespace QuickLauncher.Services;

/// <summary>
/// グローバルホットキーを管理するサービス
/// </summary>
public partial class HotkeyService
{
    public const int MOD_ALT = 0x0001;
    public const int MOD_CONTROL = 0x0002;
    public const int MOD_SHIFT = 0x0004;
    public const int MOD_WIN = 0x0008;
    public const int MOD_NOREPEAT = 0x4000;

    private Action? _onHotkeyPressed;
    private int _id = 1;

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint hWnd, int id);

    /// <summary>
    /// ホットキーを登録する
    /// </summary>
    public bool Register(nint hwnd, uint modifiers, uint key, Action onHotkeyPressed)
    {
        _onHotkeyPressed = onHotkeyPressed;
        return RegisterHotKey(hwnd, _id, modifiers | MOD_NOREPEAT, key);
    }

    /// <summary>
    /// ホットキーを解除する
    /// </summary>
    public bool Unregister(nint hwnd)
    {
        return UnregisterHotKey(hwnd, _id);
    }
}
