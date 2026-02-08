using System.Diagnostics;
using System.Runtime.InteropServices;

namespace QuickLauncher.Services;

/// <summary>
/// システムトレイにアイコンを表示するサービス
/// Win32 API (Shell_NotifyIcon) を使用
/// </summary>
public partial class TrayIconService : IDisposable
{
    private const int NIF_MESSAGE = 0x00000001;
    private const int NIF_ICON = 0x00000002;
    private const int NIF_TIP = 0x00000004;
    private const int NIM_ADD = 0x00000000;
    private const int NIM_MODIFY = 0x00000001;
    private const int NIM_DELETE = 0x00000002;

    private const int WM_USER = 0x0400;
    public const int WM_TRAYICON = WM_USER + 1;

    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_LBUTTONDBLCLK = 0x0203;

    // メニュー関連
    private const uint MF_STRING = 0x00000000;
    private const uint MF_SEPARATOR = 0x00000800;
    private const uint TPM_RETURNCMD = 0x0100;
    private const uint TPM_NONOTIFY = 0x0080;

    public const int MENU_ID_SETTINGS = 1;
    public const int MENU_ID_EXIT = 2;

    private nint _hwnd;
    private bool _isCreated;
    private Action? _onLeftClick;
    private Action<int>? _onMenuCommand;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private unsafe struct NOTIFYICONDATAW
    {
        public int cbSize;
        public nint hWnd;
        public int uID;
        public int uFlags;
        public int uCallbackMessage;
        public nint hIcon;
        public fixed char szTip[128];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [LibraryImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Shell_NotifyIconW(int dwMessage, ref NOTIFYICONDATAW lpData);

    [LibraryImport("user32.dll", EntryPoint = "LoadImageW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint LoadImageW(nint hinst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

    [LibraryImport("user32.dll", EntryPoint = "LoadIconW")]
    private static partial nint LoadIconW(nint hInstance, nint lpIconName);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint hIcon);

    [LibraryImport("user32.dll")]
    private static partial nint CreatePopupMenu();

    [LibraryImport("user32.dll", EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AppendMenuW(nint hMenu, uint uFlags, nuint uIDNewItem, string lpNewItem);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyMenu(nint hMenu);

    [LibraryImport("user32.dll")]
    private static partial int TrackPopupMenu(nint hMenu, uint uFlags, int x, int y, int nReserved, nint hWnd, nint prcRect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out POINT lpPoint);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hWnd);

    private const nint IDI_APPLICATION = 32512;
    private const uint IMAGE_ICON = 1;
    private const uint LR_LOADFROMFILE = 0x00000010;
    private const uint LR_DEFAULTSIZE = 0x00000040;

    private nint _hIcon;

    public event Action? OnShowSettings;
    public event Action? OnExit;

    /// <summary>
    /// 初期化（トレイアイコン作成）
    /// </summary>
    public void Initialize(nint hwnd, Action onLeftClick)
    {
        Create(hwnd, "QuickLauncher",
            onLeftClick: onLeftClick,
            onMenuCommand: (id) =>
            {
                switch (id)
                {
                    case MENU_ID_SETTINGS:
                        OnShowSettings?.Invoke();
                        break;
                    case MENU_ID_EXIT:
                        OnExit?.Invoke();
                        break;
                }
            });
    }

    /// <summary>
    /// トレイアイコンを作成
    /// </summary>
    private bool Create(nint hwnd, string tooltip, Action onLeftClick, Action<int> onMenuCommand)
    {
        _hwnd = hwnd;
        _onLeftClick = onLeftClick;
        _onMenuCommand = onMenuCommand;

        // アプリケーションアイコンをファイルから読み込む
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "App.ico");
        if (File.Exists(iconPath))
        {
            _hIcon = LoadImageW(nint.Zero, iconPath, IMAGE_ICON, 0, 0, LR_LOADFROMFILE | LR_DEFAULTSIZE);
        }

        // 読み込み失敗時はシステムデフォルトを使用
        if (_hIcon == nint.Zero)
        {
            _hIcon = LoadIconW(nint.Zero, IDI_APPLICATION);
        }

        var nid = new NOTIFYICONDATAW
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = hwnd,
            uID = 1,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = WM_TRAYICON,
            hIcon = _hIcon
        };

        unsafe
        {
            var tipStr = tooltip.Length > 127 ? tooltip[..127] : tooltip;
            for (int i = 0; i < tipStr.Length; i++)
            {
                nid.szTip[i] = tipStr[i];
            }
            if (tipStr.Length < 128) nid.szTip[tipStr.Length] = '\0';
        }

        _isCreated = Shell_NotifyIconW(NIM_ADD, ref nid);

        if (!_isCreated)
        {
            Debug.WriteLine($"Failed to create tray icon. Error: {Marshal.GetLastWin32Error()}");
        }

        return _isCreated;
    }

    /// <summary>
    /// コンテキストメニューを表示
    /// </summary>
    private void ShowContextMenu()
    {
        var hMenu = CreatePopupMenu();
        if (hMenu == nint.Zero) return;

        try
        {
            // メニュー項目を追加
            AppendMenuW(hMenu, MF_STRING, MENU_ID_SETTINGS, "設定...");
            AppendMenuW(hMenu, MF_SEPARATOR, 0, string.Empty);
            AppendMenuW(hMenu, MF_STRING, MENU_ID_EXIT, "終了");

            // カーソル位置を取得
            GetCursorPos(out var pt);

            // ウィンドウを前面に（メニューが正しく閉じるために必要）
            SetForegroundWindow(_hwnd);

            // メニューを表示して選択を待つ
            var cmd = TrackPopupMenu(hMenu, TPM_RETURNCMD | TPM_NONOTIFY, pt.X, pt.Y, 0, _hwnd, nint.Zero);

            if (cmd > 0)
            {
                _onMenuCommand?.Invoke(cmd);
            }
        }
        finally
        {
            DestroyMenu(hMenu);
        }
    }

    /// <summary>
    /// ウィンドウメッセージを処理
    /// </summary>
    public void ProcessMessage(nuint wParam, nint lParam)
    {
        var message = (int)(lParam & 0xFFFF);

        switch (message)
        {
            case WM_LBUTTONUP:
            case WM_LBUTTONDBLCLK:
                _onLeftClick?.Invoke();
                break;
            case WM_RBUTTONUP:
                ShowContextMenu();
                break;
        }
    }

    /// <summary>
    /// トレイアイコンを削除
    /// </summary>
    public void Remove()
    {
        if (!_isCreated) return;

        var nid = new NOTIFYICONDATAW
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _hwnd,
            uID = 1
        };

        Shell_NotifyIconW(NIM_DELETE, ref nid);
        _isCreated = false;
    }

    public void Dispose()
    {
        Remove();
        if (_hIcon != nint.Zero)
        {
            DestroyIcon(_hIcon);
            _hIcon = nint.Zero;
        }
        GC.SuppressFinalize(this);
    }
}
