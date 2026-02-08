#nullable enable
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using QuickLauncher.Services;

namespace QuickLauncher;

public partial class App : Application
{
    private Window? _mainWindow;
    private readonly IServiceProvider _serviceProvider;

    public static IServiceProvider Services => ((App)Current)._serviceProvider;

    public App()
    {
        InitializeComponent();

        // 単一インスタンスの活性化イベント購読
        Microsoft.Windows.AppLifecycle.AppInstance.GetCurrent().Activated += OnAppInstanceActivated;

        // DIコンテナの構築
        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider();
    }

    private void OnAppInstanceActivated(object? sender, Microsoft.Windows.AppLifecycle.AppActivationArguments e)
    {
        // UIスレッドで実行
        _mainWindow?.DispatcherQueue.TryEnqueue(() =>
        {
            if (_mainWindow is MainWindow mw)
            {
                mw.ShowWindow();
            }
        });
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        // Services
        services.AddSingleton<IAppSource, RegisteredAppSource>();
        services.AddSingleton<HotkeyService>();
        services.AddSingleton<TrayIconService>();

        // Windows
        services.AddTransient<MainWindow>();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _mainWindow = Services.GetRequiredService<MainWindow>();
        // _mainWindow.Activate(); // 初回起動時はウィンドウを表示しない（トレイ常駐）
    }
}
