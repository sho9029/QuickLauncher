#nullable enable
using System.Text.Json.Serialization;
using Microsoft.UI.Xaml.Media.Imaging;

namespace QuickLauncher.Models;

/// <summary>
/// 登録されたアプリケーションのエントリ
/// </summary>
public class AppEntry
{
    /// <summary>一意の識別子</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>表示名</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>アイコンのパス (exeパスまたは画像パス)</summary>
    public string IconPath { get; set; } = string.Empty;

    /// <summary>実行ファイルのパス</summary>
    public string ExecutablePath { get; set; } = string.Empty;

    /// <summary>起動時の引数 (オプション)</summary>
    public string? Arguments { get; set; }

    /// <summary>管理者として実行するかどうか</summary>
    public bool IsRunAsAdmin { get; set; }

    /// <summary>作業ディレクトリ</summary>
    public string? WorkingDirectory { get; set; }

    /// <summary>カスタムアイコンのパス</summary>
    public string? CustomIconPath { get; set; }

    /// <summary>読み込まれたアイコン画像 (JSON非シリアライズ)</summary>
    [JsonIgnore]
    public BitmapImage? IconImage { get; set; }
}
