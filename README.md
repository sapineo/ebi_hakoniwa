# えび箱庭（仮称） / Ebi Hakoniwa

2.5Dアイソメトリック・ドット絵による「えび」たちの箱庭コロニー運営シミュレーション試作プロジェクトです（Unity 6.3 LTS / C#）。

> **重要なお知らせ（素材ステータス）**  
> 本プロジェクトは現在 **PixelLab MCP 未接続（ユーザーによるAPIトークン設定および原型画像の外部送信承認待ち）** のため、ゲーム内スプライトには Python パイプラインで生成した **仮素材（`provisional_placeholder` / `is_pixellab_generated: false`）** を使用しています。PixelLab によるドット絵生成が完了したとは見なしていません。接続および承認後の導入手順は [PIXELLAB_PIPELINE.md](PIXELLAB_PIPELINE.md) を参照してください。

## 開発環境（実測確認済み）
- **Unity**: `6000.3.28f1` (Unity 6.3 LTS) — `C:\Program Files\Unity20200101\6000.3.28f1\Editor\Unity.exe`
  - 対応モジュール: `windowsstandalonesupport` / `AndroidPlayer`（同梱 SDK `android-34`〜`37.0`, NDK, OpenJDK）/ `iOSSupport`
- **Python**: `3.10.9`（`Pillow 12.1.1`, `numpy 2.0.2`）
- **その他**: `git`, `dotnet`, `adb`（`c:\platform-tools\adb.exe`）

## ディレクトリ構成
- `Assets/Scripts/Simulation/` — 描画非依存の純C#シミュレーション（`SimulationEngine`, `WorldMap`, `Pathfinder`, `ReservationSystem`, `FactorySystem`, `SaveManager`）
- `Assets/Scripts/Presentation/` — Unity描画・カメラ/タッチ入力・日本語UI・開発者検証ツール
- `Assets/Resources/Data/` — 外部データJSON（`resources.json`, `buildings.json`, `species.json`, `factory_recipes.json`, `asset_manifest.json`）
- `Assets/Resources/Sprites/` — 論理素材IDで参照されるランタイム用スプライトシート
- `Assets/Resources/Prototypes/` — 開発者ビューアー比較表示用の原型画像PNGコピー
- `Assets/Tests/EditMode/` — NUnit自動検証テスト＆人口別負荷ベンチマーク
- `ArtSource/` — 原型画像コピー（Read-Only原本から複製）、プレビューGIF、比較PNG、マスターマニフェスト
- `Tools/asset_pipeline/` — 素材検証・足元基準点整列・スプライトシート結合・マニフェスト更新Pythonツール

## ビルド・テスト・起動方法

### 1. メインシーン生成
```powershell
Start-Process -FilePath "C:\Program Files\Unity20200101\6000.3.28f1\Editor\Unity.exe" -ArgumentList @("-batchmode", "-quit", "-nographics", "-projectPath", "c:\Users\PLAYER10\Projects\Ebi_hakoniwa", "-executeMethod", "EbiHakoniwa.Editor.BuildAndTestRunner.CreateMainScene", "-logFile", "Logs\scene_gen.log") -Wait -PassThru
```

### 2. EditMode NUnit テスト実行
```powershell
Start-Process -FilePath "C:\Program Files\Unity20200101\6000.3.28f1\Editor\Unity.exe" -ArgumentList @("-batchmode", "-nographics", "-projectPath", "c:\Users\PLAYER10\Projects\Ebi_hakoniwa", "-runTests", "-testPlatform", "EditMode", "-testResults", "Logs\editmode_results.xml", "-logFile", "Logs\editmode_test.log") -Wait -PassThru
```

### 3. Windows ビルド & 実行
```powershell
Start-Process -FilePath "C:\Program Files\Unity20200101\6000.3.28f1\Editor\Unity.exe" -ArgumentList @("-batchmode", "-quit", "-nographics", "-projectPath", "c:\Users\PLAYER10\Projects\Ebi_hakoniwa", "-executeMethod", "EbiHakoniwa.Editor.BuildAndTestRunner.BuildWindows", "-logFile", "Logs\build_win.log") -Wait -PassThru
```
生成先: `Builds/Windows/EbiHakoniwa.exe`

### 4. Android APK ビルド
```powershell
Start-Process -FilePath "C:\Program Files\Unity20200101\6000.3.28f1\Editor\Unity.exe" -ArgumentList @("-batchmode", "-quit", "-nographics", "-projectPath", "c:\Users\PLAYER10\Projects\Ebi_hakoniwa", "-executeMethod", "EbiHakoniwa.Editor.BuildAndTestRunner.BuildAndroidApk", "-logFile", "Logs\build_android.log") -Wait -PassThru
```
生成先: `Builds/Android/EbiHakoniwa.apk`

## 操作方法

### PC（Windows）
- **カメラ移動**: 左ドラッグ または `WASD` / 矢印キー
- **拡大・縮小**: マウスホイール
- **選択**: えび・建物を左クリック
- **建築**: 下部「建築メニュー」→ 施設選択 → 配置場所をクリック → 「配置確定」（右クリックまたは `Esc` でキャンセル）
- **開発者ツール**: 上部「開発」ボタン または `F1` キー（キャラクタービューアー・素材ビューアー・負荷検証）

### スマートフォン（Android）
- **カメラ移動**: 1本指ドラッグ
- **拡大・縮小**: 2本指ピンチ
- **選択**: タップ
- **建築**: 建築メニューから施設選択 → タップで位置決定 → 「配置確定」ボタン（カメラ移動と誤配置を分離）
- **戻る操作**: 建築キャンセル → モーダル閉じる → 一時停止切替
