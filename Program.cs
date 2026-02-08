#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace QuickLauncher;

public class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        // 既存のインスタンスを取得
        var instances = AppInstance.GetInstances();

        // 自身が最初のインスタンスかどうか判定
        if (instances.Count > 1)
        {
            // 既に起動しているインスタンスがある場合、アクティベーションをリダイレクトして終了
            var mainInstance = instances.First();
            var activationArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
            mainInstance.RedirectActivationToAsync(activationArgs).GetAwaiter().GetResult();
            return;
        }

        // 最初のインスタンスとしての起動処理
        Application.Start((p) =>
        {
            var context = new DispatcherQueueSynchronizationContext(
                DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });
    }
}
