using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using QuickLauncher.Models;
using QuickLauncher.Services;
using Windows.Graphics;
using Windows.System;
using WinRT.Interop;

namespace QuickLauncher;

/// <summary>
/// メインウィンドウ
/// カスタムウィンドウ（タイトルバーなし）、Acrylic背景、アニメーション対応
/// Windows 11 の丸角 (Rounded Corners) 対応
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly IAppSource _appSource;
    private readonly HotkeyService _hotkeyService;
    private readonly TrayIconService _trayIconService;
    private AppWindow? _appWindow;
    private nint _hwnd;
    private bool _isVisible = false;

    // ウィンドウプロシージャのサブクラス化用
    private delegate nint WndProcDelegate(nint hWnd, uint msg, nuint wParam, nint lParam);
    private WndProcDelegate? _newWndProc;
    private nint _oldWndProc;

    private const int GWLP_WNDPROC = -4;
    private const int WM_HOTKEY = 0x0312;

    // ウィンドウスタイル操作用
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const uint WS_CAPTION = 0x00C00000;
    private const uint WS_THICKFRAME = 0x00040000;
    private const uint WS_MINIMIZEBOX = 0x00020000;
    private const uint WS_MAXIMIZEBOX = 0x00010000;
    private const uint WS_SYSMENU = 0x00080000;
    private const uint WS_EX_TOOLWINDOW = 0x00000080;
    private const uint WS_EX_APPWINDOW = 0x00040000;

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2; // 角を丸くする
    private const int DWMWCP_ROUNDSMALL = 1; // 控えめに丸くする

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint SetWindowLongPtrW(nint hWnd, int nIndex, nint dwNewLong);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint GetWindowLongPtrW(nint hWnd, int nIndex);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint CallWindowProcW(nint lpPrevWndFunc, nint hWnd, uint Msg, nuint wParam, nint lParam);

    public ObservableCollection<AppEntry> Apps { get; } = new();

    public MainWindow(IAppSource appSource, HotkeyService hotkeyService, TrayIconService trayIconService)
    {
        _appSource = appSource;
        _hotkeyService = hotkeyService;
        _trayIconService = trayIconService;

        InitializeComponent();

        // ウィンドウハンドルを取得
        _hwnd = WindowNative.GetWindowHandle(this);

        // カスタムウィンドウスタイルを適用（タイトルバー・ボタン完全削除）
        ApplyCustomWindowStyle();

        // ウィンドウの初期設定
        ConfigureWindow();

        // 背景の適用 (Acrylic優先)
        TrySetBackdrop();

        // Windows 11 の丸角を適用
        ApplyRoundedCorners();

        // アプリ一覧の読み込み
        _ = LoadAppsAsync();

        // ウィンドウプロシージャをサブクラス化
        SubclassWindow();

        // ホットキー登録
        RegisterHotkey();

        // トレイアイコン初期化
        InitializeTrayIcon();

        Activated += MainWindow_Activated;
    }

    private void CenterWindow()
    {
        if (_appWindow is null) return;

        var windowId = Win32Interop.GetWindowIdFromWindow(_hwnd);
        var displayArea = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary);
        var workArea = displayArea.WorkArea;

        const int windowWidth = 600;
        const int windowHeight = 400;

        var x = (workArea.Width - windowWidth) / 2;
        var y = (workArea.Height - windowHeight) / 2;

        _appWindow.MoveAndResize(new RectInt32(x, y, windowWidth, windowHeight));
    }

    private void ApplyRoundedCorners()
    {
        var preference = DWMWCP_ROUND;
        DwmSetWindowAttribute(_hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
    }

    private void TrySetBackdrop()
    {
        if (DesktopAcrylicController.IsSupported())
        {
            // 透明度を重視するため Acrylic を優先
            SystemBackdrop = new DesktopAcrylicBackdrop();
        }
        else if (MicaController.IsSupported())
        {
            SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };
        }
    }

    private async Task LoadAppsAsync()
    {
        var apps = await _appSource.GetAppsAsync();
        Apps.Clear();

        foreach (var app in apps)
        {
            // アイコンを非同期で読み込み
            // カスタムアイコンが設定されている場合はそれを優先
            var iconToLoad = !string.IsNullOrEmpty(app.CustomIconPath) ? app.CustomIconPath : app.IconPath;
            app.IconImage = await IconExtractor.GetIconAsync(iconToLoad);

            // 読み込めなかった場合、ExecutablePathから取得を試みる
            if (app.IconImage == null)
            {
                app.IconImage = await IconExtractor.GetIconAsync(app.ExecutablePath);
            }

            Apps.Add(app);
        }

        // 空の状態の表示切り替え
        EmptyStatePanel.Visibility = Apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AppsGridView.Visibility = Apps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UnregisterHotkey()
    {
        _hotkeyService.Unregister(_hwnd);
    }

    private async void RegisterHotkey()
    {
        // 既存の登録を解除
        UnregisterHotkey();

        // 設定読み込み
        int key = 0x20; // Default: Space
        uint modifiers = HotkeyService.MOD_ALT; // Default: Alt

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var configPath = Path.Combine(appData, "QuickLauncher", "settings.json");

        if (File.Exists(configPath))
        {
            try
            {
                var json = await File.ReadAllTextAsync(configPath);
                var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json);
                if (settings != null)
                {
                    key = settings.HotkeyKey;
                    modifiers = settings.HotkeyModifiers;

                    // 旧設定ファイル互換または初期値ゼロ対策
                    if (key == 0 && modifiers == 0)
                    {
                        key = 0x20;
                        modifiers = HotkeyService.MOD_ALT;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to load hotkey settings: {ex.Message}");
            }
        }

        // Register
        if (!_hotkeyService.Register(_hwnd, modifiers, (uint)key, ToggleVisibility))
        {
            Debug.WriteLine("Failed to register hotkey.");
        }
    }

    private void InitializeTrayIcon()
    {
        _trayIconService.Initialize(_hwnd, ToggleVisibility);
        _trayIconService.OnShowSettings += ShowSettings;
        _trayIconService.OnExit += () =>
        {
            // アプリケーション全体を終了
            Application.Current.Exit();
        };
    }

    private void SubclassWindow()
    {
        _newWndProc = new WndProcDelegate(NewWndProc);
        _oldWndProc = SetWindowLongPtrW(_hwnd, GWLP_WNDPROC, Marshal.GetFunctionPointerForDelegate(_newWndProc));
    }

    private nint NewWndProc(nint hWnd, uint msg, nuint wParam, nint lParam)
    {
        if (msg == WM_HOTKEY)
        {
            ToggleVisibility();
            return 0;
        }
        else if (msg == TrayIconService.WM_TRAYICON)
        {
            _trayIconService.ProcessMessage(wParam, lParam);
            return 0;
        }
        return CallWindowProcW(_oldWndProc, hWnd, msg, wParam, lParam);
    }

    private void ToggleVisibility()
    {
        if (_isVisible)
        {
            HideWindow();
        }
        else
        {
            ShowWindow();
        }
    }

    private void HideWindow()
    {
        // フェードアウトアニメーションなどが可能であればここで
        AppWindow.Hide();
        _isVisible = false;
    }

    public void ShowWindow()
    {
        CenterWindow(); // 常に中央に表示
        AppWindow.Show();
        // フォント最前面へ強制
        SetForegroundWindow(_hwnd);
        _isVisible = true;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hWnd);

    private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            // フォーカスが外れたら隠す
            HideWindow();
        }
    }

    private void AppsGridView_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is AppEntry app)
        {
            LaunchApp(app);
            AppsGridView.SelectedIndex = -1;
        }
    }

    private void LaunchApp(AppEntry app)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = app.ExecutablePath,
                Arguments = app.Arguments,
                UseShellExecute = true,
                WorkingDirectory = app.WorkingDirectory
            };

            if (app.IsRunAsAdmin)
            {
                startInfo.Verb = "runas";
            }

            Process.Start(startInfo);
            HideWindow();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to launch app: {ex.Message}");
        }
    }

    private void ShowSettings()
    {
        // 設定ウィンドウを開く
        var settingsWindow = new SettingsWindow(onSettingsSaved: async () =>
        {
            // 設定が保存されたらアプリ一覧を再読み込み
            await LoadAppsAsync();
            // ホットキー設定も再読み込み
            RegisterHotkey();
        });
        settingsWindow.Activate();
    }

    private void ConfigureWindow()
    {
        var windowId = Win32Interop.GetWindowIdFromWindow(_hwnd);
        _appWindow = AppWindow.GetFromWindowId(windowId);

        if (_appWindow != null)
        {
            // アイコン設定 (絶対パス)
            var iconPath = System.IO.Path.Combine(System.AppContext.BaseDirectory, "Assets", "App.ico");
            if (System.IO.File.Exists(iconPath))
            {
                _appWindow.SetIcon(iconPath);
            }

            // タイトルバーを完全に消去
            var presenter = _appWindow.Presenter as OverlappedPresenter;
            if (presenter != null)
            {
                presenter.IsMaximizable = false;
                presenter.IsMinimizable = false;
                presenter.IsResizable = false;
                presenter.SetBorderAndTitleBar(false, false);
            }
        }

        CenterWindow();
    }

    private void ApplyCustomWindowStyle()
    {
        var style = GetWindowLongPtrW(_hwnd, GWL_STYLE).ToInt32();

        // WS_CAPTIONなどを削除
        style &= ~(int)(WS_CAPTION | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU);

        SetWindowLongPtrW(_hwnd, GWL_STYLE, style);

        var exStyle = GetWindowLongPtrW(_hwnd, GWL_EXSTYLE).ToInt32();

        // ツールウィンドウとして扱い、タスクバーに表示しない
        exStyle |= (int)WS_EX_TOOLWINDOW;
        exStyle &= ~(int)WS_EX_APPWINDOW;

        SetWindowLongPtrW(_hwnd, GWL_EXSTYLE, exStyle);
    }
}
