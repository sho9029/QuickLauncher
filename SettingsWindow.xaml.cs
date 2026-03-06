#nullable enable
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
using QuickLauncher.Models;
using QuickLauncher.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace QuickLauncher;

public sealed partial class SettingsWindow : Window, INotifyPropertyChanged
{
    private readonly Action _onSettingsSaved;
    public ObservableCollection<AppEntry> RegisteredApps { get; } = new();

    private bool _isStartupEnabled;
    public bool IsStartupEnabled
    {
        get => _isStartupEnabled;
        set
        {
            if (_isStartupEnabled != value)
            {
                _isStartupEnabled = value;
                OnPropertyChanged();
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public SettingsWindow(Action onSettingsSaved)
    {
        _onSettingsSaved = onSettingsSaved;
        InitializeComponent();

        // タイトル設定
        Title = "QuickLauncher Settings";

        // ウィンドウハンドル、ID、AppWindowの取得
        var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hWnd);
        var appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);

        if (appWindow != null)
        {
            // アイコン設定 (絶対パス)
            var iconPath = System.IO.Path.Combine(System.AppContext.BaseDirectory, "Assets", "App.ico");
            if (System.IO.File.Exists(iconPath))
            {
                appWindow.SetIcon(iconPath);
            }

            // ウィンドウサイズ設定
            appWindow.Resize(new Windows.Graphics.SizeInt32(450, 800));
        }

        LoadCurrentApps();
        LoadSettings();
    }

    private async void LoadSettings()
    {
        // スタートアップ状態確認
        await UpdateStartupToggleState();

        // ホットキー設定読み込み（settings.jsonがあれば）
        LoadHotkeySetting();
    }

    private async Task UpdateStartupToggleState()
    {
        try
        {
            var startupTask = await Windows.ApplicationModel.StartupTask.GetAsync("QuickLauncherStartup");
            IsStartupEnabled = (startupTask.State == Windows.ApplicationModel.StartupTaskState.Enabled);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to get startup task status: {ex.Message}");
            IsStartupEnabled = false;
        }
    }

    private async Task SetStartupTaskAsync(bool enable)
    {
        try
        {
            var startupTask = await Windows.ApplicationModel.StartupTask.GetAsync("QuickLauncherStartup");
            if (enable)
            {
                var state = await startupTask.RequestEnableAsync();
                // ユーザーが拒否した場合などはEnabledにならない可能性がある
                Debug.WriteLine($"Startup task enable request result: {state}");
            }
            else
            {
                startupTask.Disable();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to set startup task: {ex.Message}");
        }
    }

    private int _currentKey = 32; // Default: Space

    private async void LoadHotkeySetting()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var configPath = Path.Combine(appData, "QuickLauncher", "settings.json");

        if (File.Exists(configPath))
        {
            try
            {
                var json = await File.ReadAllTextAsync(configPath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json);
                if (settings != null)
                {
                    _currentKey = settings.HotkeyKey;
                    HotkeyTextBox.Text = ((Windows.System.VirtualKey)_currentKey).ToString();

                    var mods = settings.HotkeyModifiers;

                    // 修飾キーの優先順位設定（Win > Ctrl > Shift > Alt）
                    if ((mods & HotkeyService.MOD_WIN) != 0) ModifierCombo.SelectedValue = "8";
                    else if ((mods & HotkeyService.MOD_CONTROL) != 0) ModifierCombo.SelectedValue = "2";
                    else if ((mods & HotkeyService.MOD_SHIFT) != 0) ModifierCombo.SelectedValue = "4";
                    else ModifierCombo.SelectedValue = "1";
                }
            }
            catch { }
        }
        else
        {
            // Default: Alt + Space
            HotkeyTextBox.Text = "Space";
            ModifierCombo.SelectedValue = "1"; // Alt
        }
    }

    private void HotkeyTextBox_PreviewKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        e.Handled = true;

        // 修飾キー単体は無視
        if (e.Key == Windows.System.VirtualKey.Control ||
            e.Key == Windows.System.VirtualKey.Shift ||
            e.Key == Windows.System.VirtualKey.Menu ||
            e.Key == Windows.System.VirtualKey.LeftWindows ||
            e.Key == Windows.System.VirtualKey.RightWindows)
        {
            return;
        }

        _currentKey = (int)e.Key;
        HotkeyTextBox.Text = e.Key.ToString();
    }

    private async Task SaveSettingsAsync()
    {
        // スタートアップ設定保存
        await SetStartupTaskAsync(IsStartupEnabled);

        // ホットキー設定保存
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var configDir = Path.Combine(appData, "QuickLauncher");
        var configPath = Path.Combine(configDir, "settings.json");

        uint modifiers = 0;
        if (ModifierCombo.SelectedValue?.ToString() is string valStr && uint.TryParse(valStr, out uint val))
        {
            modifiers = val;
        }

        var settings = new AppSettings
        {
            HotkeyKey = _currentKey,
            HotkeyModifiers = modifiers
        };
        var json = JsonSerializer.Serialize(settings);
        await File.WriteAllTextAsync(configPath, json);
    }

    private async void LoadCurrentApps()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var configPath = Path.Combine(appData, "QuickLauncher", "apps.json");

        if (File.Exists(configPath))
        {
            try
            {
                var json = await File.ReadAllTextAsync(configPath);
                var apps = JsonSerializer.Deserialize<List<AppEntry>>(json);

                if (apps != null)
                {
                    RegisteredApps.Clear();
                    foreach (var app in apps)
                    {
                        // リスト表示用アイコン取得
                        var iconToLoad = !string.IsNullOrEmpty(app.CustomIconPath) ? app.CustomIconPath : app.IconPath;
                        app.IconImage = await IconExtractor.GetIconAsync(iconToLoad);
                        if (app.IconImage == null)
                        {
                            app.IconImage = await IconExtractor.GetIconAsync(app.ExecutablePath);
                        }
                        RegisteredApps.Add(app);
                    }
                    RegisteredAppsList.ItemsSource = RegisteredApps;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to load apps: {ex.Message}");
            }
        }
    }

    private async void WorkDirBrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

        picker.SuggestedStartLocation = PickerLocationId.ComputerFolder;

        var folder = await picker.PickSingleFolderAsync();
        if (folder != null)
        {
            WorkDirInput.Text = folder.Path;
        }
    }

    private async void IconBrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

        picker.FileTypeFilter.Add(".exe");
        picker.FileTypeFilter.Add(".ico");
        picker.FileTypeFilter.Add(".png");
        picker.FileTypeFilter.Add(".jpg");
        picker.SuggestedStartLocation = PickerLocationId.ComputerFolder;

        var file = await picker.PickSingleFileAsync();
        if (file != null)
        {
            IconPathInput.Text = file.Path;
            IconPreviewImage.Source = await IconExtractor.GetIconAsync(file.Path);
        }
    }

    private void IconResetButton_Click(object sender, RoutedEventArgs e)
    {
        IconPathInput.Text = "";
        IconPreviewImage.Source = null;
    }

    private async void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();

        // WinUI 3 Window ハンドル取得
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

        picker.FileTypeFilter.Add(".exe");
        picker.FileTypeFilter.Add(".lnk");
        picker.SuggestedStartLocation = PickerLocationId.ComputerFolder;

        var file = await picker.PickSingleFileAsync();
        if (file != null)
        {
            PathInput.Text = file.Path;
            if (string.IsNullOrEmpty(NameInput.Text))
            {
                NameInput.Text = file.DisplayName;
            }
        }
    }

    private async void AddAppButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(PathInput.Text) || string.IsNullOrWhiteSpace(NameInput.Text))
        {
            return;
        }

        if (RegisteredAppsList.SelectedItem is AppEntry selectedApp)
        {
            // Update existing
            selectedApp.Name = NameInput.Text;
            selectedApp.ExecutablePath = PathInput.Text;
            selectedApp.Arguments = ArgsInput.Text ?? "";
            selectedApp.IconPath = PathInput.Text;
            selectedApp.IsRunAsAdmin = AdminCheckBox.IsChecked ?? false;
            selectedApp.WorkingDirectory = WorkDirInput.Text;
            selectedApp.CustomIconPath = IconPathInput.Text;

            var iconToLoad = !string.IsNullOrEmpty(selectedApp.CustomIconPath) ? selectedApp.CustomIconPath : selectedApp.ExecutablePath;
            selectedApp.IconImage = await IconExtractor.GetIconAsync(iconToLoad);

            var index = RegisteredApps.IndexOf(selectedApp);
            if (index >= 0)
            {
                RegisteredApps[index] = selectedApp;
            }

            RegisteredAppsList.SelectedItem = null;
        }
        else
        {
            // Add new
            var app = new AppEntry
            {
                Id = Guid.NewGuid().ToString(),
                Name = NameInput.Text,
                ExecutablePath = PathInput.Text,
                Arguments = ArgsInput.Text ?? "",
                IconPath = PathInput.Text,
                IsRunAsAdmin = AdminCheckBox.IsChecked ?? false,
                WorkingDirectory = WorkDirInput.Text,
                CustomIconPath = IconPathInput.Text
            };

            var iconToLoad = !string.IsNullOrEmpty(app.CustomIconPath) ? app.CustomIconPath : app.ExecutablePath;
            app.IconImage = await IconExtractor.GetIconAsync(iconToLoad);
            RegisteredApps.Add(app);
        }

        ClearInputs();
    }

    private void RegisteredAppsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RegisteredAppsList.SelectedItem is AppEntry app)
        {
            NameInput.Text = app.Name;
            PathInput.Text = app.ExecutablePath;
            ArgsInput.Text = app.Arguments;
            AdminCheckBox.IsChecked = app.IsRunAsAdmin;
            WorkDirInput.Text = app.WorkingDirectory ?? "";
            IconPathInput.Text = app.CustomIconPath ?? "";
            IconPreviewImage.Source = app.IconImage;

            ActionAppButton.Content = "Update App";
            ClearSelectionButton.Visibility = Visibility.Visible;
            NameInput.Header = "Display Name (Editing)";
        }
        else
        {
            ClearInputs();
        }
    }

    private void ClearSelectionButton_Click(object sender, RoutedEventArgs e)
    {
        RegisteredAppsList.SelectedItem = null;
    }

    private void ClearInputs()
    {
        NameInput.Text = "";
        PathInput.Text = "";
        ArgsInput.Text = "";
        AdminCheckBox.IsChecked = false;
        WorkDirInput.Text = "";
        IconPathInput.Text = "";
        IconPreviewImage.Source = null;

        ActionAppButton.Content = "Add to List";
        ClearSelectionButton.Visibility = Visibility.Collapsed;
        NameInput.Header = "Display Name";
    }

    private void RemoveAppButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string id)
        {
            var app = RegisteredApps.FirstOrDefault(a => a.Id == id);
            if (app != null)
            {
                RegisteredApps.Remove(app);
            }
        }
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var configDir = Path.Combine(appData, "QuickLauncher");
        var configPath = Path.Combine(configDir, "apps.json");

        if (!Directory.Exists(configDir))
        {
            Directory.CreateDirectory(configDir);
        }

        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping // 日本語をそのまま保存
        };

        var json = JsonSerializer.Serialize(RegisteredApps, options);
        await File.WriteAllTextAsync(configPath, json);

        // その他の設定保存
        await SaveSettingsAsync();

        _onSettingsSaved?.Invoke();
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    // ドラッグ＆ドロップ処理
    private void Grid_DragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "Add to QuickLauncher";
        }
        else
        {
            e.AcceptedOperation = DataPackageOperation.None;
        }
    }

    private async void Grid_Drop(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            var items = await e.DataView.GetStorageItemsAsync();
            if (items.Count > 0 && items[0] is StorageFile file)
            {
                var ext = Path.GetExtension(file.Path).ToLower();
                if (ext == ".exe" || ext == ".lnk")
                {
                    PathInput.Text = file.Path;
                    NameInput.Text = file.DisplayName;
                }
            }
        }
    }
}
