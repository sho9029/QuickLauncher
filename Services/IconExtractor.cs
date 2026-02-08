using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace QuickLauncher.Services;

/// <summary>
/// 実行ファイルからアイコンを取得するサービス
/// Windows Storage APIを使用
/// </summary>
public static class IconExtractor
{
    /// <summary>
    /// ファイルパスからサムネイル（アイコン）を取得
    /// </summary>
    public static async Task<BitmapImage?> GetIconAsync(string filePath)
    {
        if (string.IsNullOrEmpty(filePath))
        {
            return null;
        }

        try
        {
            // .lnkの場合はターゲットパス解決を試みる
            if (filePath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                var (target, icon) = GetShortcutInfo(filePath);

                // IconLocationのパスが存在すればそれを優先（カスタムアイコン）
                if (!string.IsNullOrEmpty(icon))
                {
                    // 環境変数などが含まれる場合があるので展開（WScript.Shellは展開済みを返すことが多いが念のためResolveFilePathを通すか、ここでもExpandする）
                    // ここではResolveFilePathに任せるため、パスとして採用
                    // ただし、IconLocationが",0"のようにパスがない場合もあるので注意
                    // GetShortcutInfo内でパス部分のみ抽出済みとする
                    if (File.Exists(icon))
                    {
                        filePath = icon;
                    }
                    else
                    {
                        // 解決できない場合はターゲットを使用
                        if (!string.IsNullOrEmpty(target) && File.Exists(target))
                        {
                            filePath = target;
                        }
                    }
                }
                else if (!string.IsNullOrEmpty(target) && File.Exists(target))
                {
                    filePath = target;
                }
            }

            // ファイルが存在するか確認（システムコマンドの場合はPATHを検索）
            var resolvedPath = ResolveFilePath(filePath);
            if (resolvedPath == null)
            {
                System.Diagnostics.Debug.WriteLine($"[IconExtractor] Path resolution failed for: {filePath}");
                return null;
            }

            var file = await StorageFile.GetFileFromPathAsync(resolvedPath);
            var thumbnail = await file.GetThumbnailAsync(ThumbnailMode.SingleItem, 48);

            if (thumbnail != null)
            {
                var bitmap = new BitmapImage();
                await bitmap.SetSourceAsync(thumbnail);
                return bitmap;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[IconExtractor] Error getting icon for {filePath}: {ex.Message}");
        }

        return null;
    }

    private static (string?, string?) GetShortcutInfo(string shortcutPath)
    {
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type != null)
            {
                dynamic? shell = Activator.CreateInstance(type);
                if (shell != null)
                {
                    dynamic shortcut = shell.CreateShortcut(shortcutPath);
                    string targetPath = shortcut.TargetPath;
                    string iconLocation = shortcut.IconLocation;

                    string? iconPath = null;
                    if (!string.IsNullOrEmpty(iconLocation))
                    {
                        // IconLocation format: "C:\Path\To\File.exe, 0"
                        var idx = iconLocation.LastIndexOf(',');
                        if (idx >= 0)
                        {
                            iconPath = iconLocation.Substring(0, idx);
                        }
                        else
                        {
                            iconPath = iconLocation;
                        }
                    }

                    return (targetPath, iconPath);
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[IconExtractor] Failed to resolve shortcut {shortcutPath}: {ex.Message}");
        }
        return (null, null);
    }

    /// <summary>
    /// ファイルパスを解決（相対パスやコマンドをフルパスに変換）
    /// </summary>
    private static string? ResolveFilePath(string filePath)
    {
        // 既にフルパスの場合
        if (Path.IsPathRooted(filePath) && File.Exists(filePath))
        {
            return filePath;
        }

        // .exeが省略されている場合は追加
        var searchPath = filePath;
        if (!searchPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            searchPath += ".exe";
        }

        // フルパスの場合
        if (Path.IsPathRooted(searchPath) && File.Exists(searchPath))
        {
            return searchPath;
        }

        // PATH環境変数から検索
        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (pathEnv != null)
        {
            foreach (var dir in pathEnv.Split(';'))
            {
                var fullPath = Path.Combine(dir, searchPath);
                if (File.Exists(fullPath))
                {
                    return fullPath;
                }
            }
        }

        // System32から検索
        var system32Path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), searchPath);
        if (File.Exists(system32Path))
        {
            return system32Path;
        }

        // Windowsフォルダから検索
        var windowsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), searchPath);
        if (File.Exists(windowsPath))
        {
            return windowsPath;
        }

        return null;
    }
}
