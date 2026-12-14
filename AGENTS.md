# AGENTS.md — AI開発者向け共通開発規約

今後のフェーズ（PixelLab MCP 本番生成、追加機能、Android 実機最適化など）を担当する AI 開発者は、以下を厳守すること。

## 1. 既存プロジェクトおよび原型素材の取り扱い
- 隣接プロジェクト `C:\Users\PLAYER10\Projects\EbiEscape` 等は **完全読み取り専用（Read-Only）** として扱う。ソースコード・画像・設定を一切編集・削除・移動しない。
- 原型画像は `ArtSource/Prototypes/`、生成済みドット絵は `Assets/Resources/Sprites/` に分離管理する。

## 2. PixelLab MCP・費用・機密情報の厳守
- APIキー・Bearerトークン等をソースコード、JSON、ログ、Git、成果物に含めない。
- 有料プラン契約・従量課金・原型画像の外部サービス初送信は、ユーザーの明示的承認なく実行しない。
- 仮素材（`local_provisional_placeholder`）を PixelLab 生成素材として報告しない。`asset_manifest.json` の `is_pixellab_generated` を常に正直に維持する。
- PixelLab から取得した素材は必ず `Tools/asset_pipeline/import_pixellab.py`（または同等の検証・基準点整列・マニフェスト更新パイプライン）を通して組み込み、Unity C# コードに個別ファイルパスを直書きしない。

## 3. アーキテクチャおよび Unity 6.3 LTS 固有の注意点
- **Simulation / Presentation 分離**: `Assets/Scripts/Simulation/` 内に `MonoBehaviour`, `UnityEngine.UI`, 描画ロジックを持ち込まない。
- **Unity 6 フォント**: `Arial.ttf` は Unity 6 に存在しない。動的OSフォント + `Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")` フォールバックを使うこと（`UIFontHelper` 参照）。
- **Unity 6 Android 資産読込**: `StreamingAssets` への `File.ReadAllText` は Android APK で失敗するため、読み取り専用データは `Assets/Resources/Data/` へ配置し `Resources.Load<TextAsset>` で読み込むこと。
- **PowerShell 5.1 コマンド実行**: `&&` / `||` は使わず `;` を使用する。また `Unity.exe` のバッチモード実行は `Start-Process -Wait -PassThru` で終了コードを待機すること。

## 4. 検証の誠実性
- 実施していないテスト（例: Android 実機テスト、PixelLab 生成物の目視確認）を「合格」と記録しない。必ず実測ログと未実施項目を分離して記載する。

## 5. Stage 1・Codex 並行開発に関する追加規約
- **ドット絵本番生成の一時保留**: PixelLab MCP による新規追加生成（他種えび・残り建物・地下/高架水路等）はユーザー指示により保留中。まずゲームシステム完成を優先し、新規必要素材は `Tools/asset_pipeline/generate_stage1_placeholders.py` の仮素材 (`local_provisional_placeholder`) で補い、既存 55 件の PixelLab 生成アセットをそのまま保持する。
- **Simulation / Platform 分離**: `TaskbarOverlayController.cs` の Win32 P/Invoke は必ず `#if UNITY_STANDALONE_WIN && !UNITY_EDITOR` で囲み、Editor や Android ビルドを壊さないこと。
- **Codex 並行開発ハンドオフ**: 構造変更・新JSONスキーマ・テスト/ビルド手順の変更時は [CODEX_HANDOFF.md](CODEX_HANDOFF.md) と EditMode テストを同期更新し、`master` へクリーンにコミットする。
