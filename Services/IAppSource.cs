using QuickLauncher.Models;

namespace QuickLauncher.Services;

/// <summary>
/// アプリケーション一覧を提供するインターフェース
/// </summary>
/// <remarks>
/// 疎結合設計により、登録制 (RegisteredAppSource) から
/// ディレクトリ列挙 (DirectoryAppSource) への変更が容易
/// </remarks>
public interface IAppSource
{
    /// <summary>
    /// 登録されたアプリケーション一覧を取得
    /// </summary>
    Task<IEnumerable<AppEntry>> GetAppsAsync();
}
