# QuickLauncher

Windows向けのシンプルな軽量アプリケーションランチャー。ホットキーとシステムトレイ常駐により、作業を中断させないスムーズな起動が可能。

## 機能
- **ホットキー表示**: `Alt + Space`（デフォルト）で瞬時に表示/非表示を切り替え。
- **システムトレイ常駐**: バックグラウンド常駐。右クリックメニューから設定や終了が可能。
- **サイレント起動**: Windows起動時はウィンドウを表示せずトレイに隠れた状態で開始。
- **アプリアイコン自動抽出**: 登録したアプリのアイコンを自動で取得して表示。

## 開発環境
- .NET 10.0
- Windows App SDK / WinUI 3
- Visual Studio 2022 (推奨)

## ビルド・パブリッシュ手順

### ビルド

```powershell
dotnet build QuickLauncher.csproj -p:Platform=x64
```

### パブリッシュ
配布用パッケージ（MSIX）を作成するコマンド。

```powershell
dotnet publish QuickLauncher.csproj -c Release -p:Platform=x64 -p:PublishReadyToRun=true
```

出力先：
`bin/x64/Release/net10.0-windows10.0.../win-x64/AppPackages/`

## コード署名（.pfx）の設定手順

WinUI 3 の MSIX パッケージをビルド・インストールするには、コード署名証明書が必要です。

### 1. 自己署名証明書の作成
PowerShell（管理者）で以下のコマンドを実行して、テスト用の証明書を作成します。

```powershell
$cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject "CN=QuickLauncherDev" -KeyUsage DigitalSignature -FriendlyName "QuickLauncher Development Certificate" -NotAfter (Get-Date).AddYears(1)
```

### 2. PFX ファイルの作成
作成した証明書をパスワード付きでファイルとして書き出します。

```powershell
$pwd = ConvertTo-SecureString -String "YourPasswordHere" -Force -AsPlainText
Export-PfxCertificate -Cert $cert -FilePath "QuickLauncher_Key.pfx" -Password $pwd
```

### 3. プロジェクトへの適用
1. Visual Studio でプロジェクトを開きます。
2. `Package.appxmanifest` をダブルクリックして開きます。
3. 「パッケージ化」タブを選択します。
4. 「証明書の選択」から、作成した `.pfx` ファイルを選択します。

## ライセンス
[MIT License](LICENSE)
