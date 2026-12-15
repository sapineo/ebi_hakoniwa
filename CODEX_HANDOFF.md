# CODEX_HANDOFF.md — Codex 並行開発ハンドオフガイド

最終更新: 2026-12-15  
対象リポジトリ: `c:\Users\PLAYER10\Projects\Ebi_hakoniwa` (`master` ブランチ)  
Unity バージョン: **Unity 6.3 LTS (`6000.3.28f1`)**

---

## 1. プロジェクト方針・現在の到達点
- **販売目標**: Steam 向け販売（デスクワークしながらWindowsタスクバー常駐で眺めて遊べる＋開いてガッツリ管理もできる箱庭ゲーム）。長期バランスとしては「1ヶ月ほど放置で到達し、手動介入・強化・水路最適化で大きく短縮可能」な成長曲線を `stages.json` の `progressionPaceScale` で調整可能にしている。
- **グラフィック方針**: ドット絵の本番生成（PixelLab MCP）は**一旦保留**。まずゲームシステム（Stage 1「ころも水郷の村」）を仮素材＋既存 PixelLab 素材で完全動作させ、後から `Tools/asset_pipeline/` 経由で論理アセットID単位で差し替える。
- **完了している Stage 1 コアシステム**:
  - ステージ定義と固定文化テーマ（大きな文明進化なし・人口 & 平均満足度 & 行動不能0のクリア判定）
  - 住民の不死＋体力0 / 不満MAX による `Immobilized`（行動不能・デッドロックせず時間経過/住居/管理者ケアで復帰）
  - 水路システム（3層データ構造 `Underground / Surface / Elevated`＋Stage 1地上水路UI＋通過人数による渋滞減速・色/警告表示・経路回避・地上移動速度低下 `0.40x`）
  - 専門職えび（`commander_ebi` 指揮官えび / `traffic_ebi` 交通えび / `mama_ebi` ままえび）の早期生産レシピと自動行動、および各機能のプレイヤーON/OFF禁止トグル（`AutomationPolicy`）
  - 種族別・同種族全体共有の 3段階強化ツリー（`UpgradeTreeSystem` + `upgrade_trees.json`）
  - Windows タスクバー常駐コンパクトモード（`TaskbarOverlayController` + `TaskbarMiniHud`、常駐時24FPS省電力・開始直前のウィンドウ位置記録）
  - バックグラウンド動作 (`Application.runInBackground = true`) ＋ 最大24時間適応オフライン進行・一時停止尊重・セーブ保護 (`SaveManager` v3 退避退護＋60秒自動保存)

---

## 2. ディレクトリ構成とコード境界

| パス | 役割 | 編集ルール |
|---|---|---|
| `Assets/Scripts/Simulation/` | 純C#シミュレーション（`EbiHakoniwa.Simulation.asmdef`） | **`MonoBehaviour` / `UnityEngine.UI` / `SpriteRenderer` 禁止** |
| `Assets/Scripts/Presentation/` | 描画・入力・UI・Win32常駐制御 | `SimulationEngine` の公開API・イベントのみ参照 |
| `Assets/Tests/EditMode/` | NUnit 自動テスト (`SimulationTests.cs` 全40件) | ロジック変更・機能追加時は必ずテスト追加＆全件合格を維持 |
| `Assets/Resources/Data/` | 外部JSONデータ（Android APK対応のため `Resources.Load` 使用） | 数値をC#にハードコードせずJSONへ外出し |
| `Assets/Resources/Sprites/` | 実行時スプライト（PixelLab生成物＋仮素材） | 論理IDは `asset_manifest.json` 経由で管理 |
| `Tools/asset_pipeline/` | Python Pillow 素材生成・PixelLab取込パイプライン | 新規仮素材は `generate_stage1_placeholders.py` 等で生成 |

---

## 3. 主要JSONスキーマ (`Assets/Resources/Data/`)

1. **`stages.json` (`StageDefList`)**
   - `id`, `name`, `cultureTheme`, `description`, `mapWidth`, `mapHeight`, `mapSeed`
   - `progressionPaceScale`（`1.0` = Stage 1試作検証テンポ、長期放置向け調整用）
   - `clearTargetPopulation` (`20`), `clearTargetSatisfaction` (`80.0`), `clearHoldSeconds` (`8.0`)
   - `offWaterwaySpeedFactor` (`0.40`), `waterwayBaseSpeedFactor` (`1.65`), `waterwayCongestionCapacity` (`2`), `waterwayCostLumber` (`1`)
2. **`species.json` (`SpeciesDefList`)**
   - `role` フィールド追加: `"Worker"` / `"Commander"` / `"Traffic"` / `"Mama"`
   - 登録済み 8種: `ebifly`, `commander_ebi`, `traffic_ebi`, `mama_ebi`, `sakuraebi`, `black_tiger`, `kurumaebi`, `ise_ebi`
3. **`factory_recipes.json` (`RecipeDefList`)**
   - `commander_ebi` (`6/6/1`), `traffic_ebi` (`8/8/2`), `mama_ebi` (`10/10/2`) を早期アンロック可能レシピとして追加済み
4. **`upgrade_trees.json` (`UpgradeTreeDefList`)**
   - 種族別強化ノード20件 (`id`, `speciesId`, `tier`, `prerequisiteId`, `costs[]`, `moveSpeedBonusPct`, `workSpeedBonusPct`, `carryCapacityBonus`, `staminaDrainReductionPct`, `satisfactionBonus`, `autoCooldownReductionPct`, `congestionResistancePct`)
5. **`asset_manifest.json`**
   - 合計 307 エントリ（うち既存 PixelLab 生成物 `55` 件は `is_pixellab_generated: true` を厳密保全、Stage 1 追加仮素材・装飾3種は `local_provisional_placeholder`）。

---

## 4. 開発・検証・ビルドコマンド (Windows PowerShell 5.1)

> **注意**: Windows PowerShell 5.1 では `&&` / `||` は使わず `;` を使用すること。Unity CLI は `Start-Process -Wait -PassThru` で終了コードを待つ。

### EditMode 自動テスト（40件）
```powershell
$p = Start-Process -FilePath "C:\Program Files\Unity20200101\6000.3.28f1\Editor\Unity.exe" -ArgumentList "-batchmode -nographics -projectPath c:\Users\PLAYER10\Projects\Ebi_hakoniwa -runTests -testPlatform EditMode -testResults c:\Users\PLAYER10\Projects\Ebi_hakoniwa\Logs\editmode_results.xml -logFile c:\Users\PLAYER10\Projects\Ebi_hakoniwa\Logs\UnityEditModeTest.log" -Wait -PassThru
$p.ExitCode
```

### Windows x64 ビルド & Stage 1 スクリーンショット撮影
```powershell
$p = Start-Process -FilePath "C:\Program Files\Unity20200101\6000.3.28f1\Editor\Unity.exe" -ArgumentList "-batchmode -nographics -quit -projectPath c:\Users\PLAYER10\Projects\Ebi_hakoniwa -executeMethod EbiHakoniwa.Editor.BuildAndTestRunner.BuildWindows -logFile c:\Users\PLAYER10\Projects\Ebi_hakoniwa\Logs\UnityBuildWindows.log" -Wait -PassThru
$p.ExitCode

Start-Process -FilePath "c:\Users\PLAYER10\Projects\Ebi_hakoniwa\Builds\Windows\EbiHakoniwa.exe" -ArgumentList "-captureStage1Dir c:\Users\PLAYER10\Projects\Ebi_hakoniwa\ArtSource\Previews\stage1 -screen-width 1280 -screen-height 720 -screen-fullscreen 0" -Wait -PassThru
```

### Android APK ビルド
```powershell
$p = Start-Process -FilePath "C:\Program Files\Unity20200101\6000.3.28f1\Editor\Unity.exe" -ArgumentList "-batchmode -nographics -quit -projectPath c:\Users\PLAYER10\Projects\Ebi_hakoniwa -executeMethod EbiHakoniwa.Editor.BuildAndTestRunner.BuildAndroidApk -logFile c:\Users\PLAYER10\Projects\Ebi_hakoniwa\Logs\UnityBuildAndroid.log" -Wait -PassThru
$p.ExitCode
```

### Stage 1 仮素材パイプライン再生成
```powershell
python Tools\asset_pipeline\generate_stage1_placeholders.py
```

---

## 5. Codex との並行開発ルール・次期拡張ポイント
1. **作業分担しやすい境界**:
   - **Simulation 側**: Stage 2 以降の地下/高架水路（スロープタイル・`WaterwayLayer.Underground/Elevated` の建設許可解除・多層コスト）、Stage別カルチャー定義追加、長期1ヶ月バランスの `progressionPaceScale` 調整。
   - **Presentation / Steam 側**: Steamworks SDK（実績・Steamクラウドセーブ検討）、タスクバー常駐時の省GPUモード、3層水路の半透明スライス表示、本ドット絵差し替え。
2. **絶対に壊さない不変条件**:
   - `Simulation/` に Unity 描画/UI 依存を入れない。
   - `Assets/Resources/Sprites/` の既存 `pixellab_*` ファイルと `asset_manifest.json` の `is_pixellab_generated: true` (55件) を上書き・削除しない。
   - `C:\Users\PLAYER10\Projects\EbiEscape` は引き続き **完全 Read-Only**。
   - APIキー・トークンを Git 管理対象に絶対に含めない。
   - コミット前には必ず `EditMode` 全テスト (`40/40`+) の合格を確認すること。
