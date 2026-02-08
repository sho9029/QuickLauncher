using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using QuickLauncher.Models;

namespace QuickLauncher.Services;

/// <summary>
/// JSONファイルからアプリ設定を読み込む
/// </summary>
public class RegisteredAppSource : IAppSource
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping // Unicodeエスケープを無効化
    };

    /// <summary>
    /// 設定ファイルのパスを取得
    /// </summary>
    private static string GetConfigPath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var configDir = Path.Combine(appData, "QuickLauncher");

        // ディレクトリが存在しない場合は作成
        if (!Directory.Exists(configDir))
        {
            Directory.CreateDirectory(configDir);
        }

        return Path.Combine(configDir, "apps.json");
    }

    public async Task<IEnumerable<AppEntry>> GetAppsAsync()
    {
        var configPath = GetConfigPath();

        // 設定ファイルが存在しない場合はサンプルを作成
        if (!File.Exists(configPath))
        {
            await CreateSampleConfigAsync(configPath);
        }

        try
        {
            var json = await File.ReadAllTextAsync(configPath);
            var apps = JsonSerializer.Deserialize<List<AppEntry>>(json, JsonOptions);
            return apps ?? [];
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to load config: {ex.Message}");
            return [];
        }
    }

    /// <summary>
    /// サンプル設定ファイルを作成
    /// </summary>
    private static async Task CreateSampleConfigAsync(string path)
    {
        // Windows標準のアイコンパスを使用
        var systemRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        var sampleApps = new List<AppEntry>
        {
            new()
            {
                Id = "notepad",
                Name = "メモ帳",
                IconPath = Path.Combine(systemRoot, "System32", "notepad.exe"),
                ExecutablePath = "notepad.exe"
            },
            new()
            {
                Id = "calc",
                Name = "電卓",
                IconPath = Path.Combine(systemRoot, "System32", "calc.exe"),
                ExecutablePath = "calc.exe"
            },
            new()
            {
                Id = "explorer",
                Name = "エクスプローラー",
                IconPath = Path.Combine(systemRoot, "explorer.exe"),
                ExecutablePath = "explorer.exe"
            }
        };

        var json = JsonSerializer.Serialize(sampleApps, JsonOptions);
        await File.WriteAllTextAsync(path, json);
    }
}
